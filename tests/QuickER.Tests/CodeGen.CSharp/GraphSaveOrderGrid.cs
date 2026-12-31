using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Linq;
using QuickER.Runtime;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp;

/// <summary>行が書く一意な名前の決め方（網の水準）</summary>
internal enum GridName
{
    /// <summary>保存先の行と同じ名前のまま</summary>
    Kept,

    /// <summary>どの行も持っていない名前</summary>
    Free,

    /// <summary>ほかの行が保存先で持っている名前</summary>
    Taken,
}

/// <summary>ほかの行の名前を取る行が書く綴り（網の水準。どちらも、DB の列の照合順序では同じ名前になる）</summary>
internal enum GridSpelling
{
    /// <summary>持ち主と同じ綴り</summary>
    Same,

    /// <summary>大文字小文字だけ違う綴り</summary>
    OtherCase,

    /// <summary>末尾の空白だけ違う綴り</summary>
    TrailingSpace,
}

/// <summary>順の総当たりの 1 行</summary>
/// <param name="State">行の操作</param>
/// <param name="Above">グラフの親の番号（-1 は根）</param>
/// <param name="StoredAbove">保存先の行が指す親の番号（-1 は NULL か、保存先に行が無い）</param>
/// <param name="Name">書く名前の決め方</param>
/// <param name="TakenFrom">名前の持ち主の番号（<see cref="GridName.Taken"/> のときだけ。ほかは -1）</param>
/// <param name="Link">グラフの親でない外部キーが指す行の番号（-1 は NULL）</param>
/// <param name="StoredLink">保存先の行の、グラフの親でない外部キーが指す行の番号（-1 は NULL か、保存先に行が無い）</param>
internal sealed record GridRow(
    RowState State,
    int Above,
    int StoredAbove,
    GridName Name,
    int TakenFrom,
    int Link = -1,
    int StoredLink = -1
)
{
    /// <summary>保存先に行があるか</summary>
    public bool IsStored => State != RowState.Added;
}

/// <summary>順の総当たりの 1 組（1 つの表の行の木と、保存先の行）</summary>
/// <param name="Rows">行（番号の順。グラフの親は自分より小さい番号）</param>
internal sealed record GridCase(IReadOnlyList<GridRow> Rows)
{
    private readonly bool[] _deleted = DeletedRows(Rows);

    /// <summary>ほかの行の名前を取る行が、その名前を書く綴り</summary>
    public GridSpelling TakenSpelling { get; init; }

    /// <summary>行と、その上の行をグラフの下から順に並べる</summary>
    public IEnumerable<int> SelfAndAbove(int row)
    {
        for (var at = row; at >= 0; at = Rows[at].Above)
        {
            yield return at;
        }
    }

    /// <summary>保存が行を消すか（行か、その上のどれかに削除の印がある）</summary>
    public bool IsDeleted(int row) => _deleted[row];

    /// <summary>保存が行に流す文（<c>null</c> は流さない）</summary>
    public GridStatement? StatementOf(int row) =>
        IsDeleted(row)
            ? Rows[row].IsStored
                ? GridStatement.Delete
                : null
            : Rows[row].State switch
            {
                RowState.Added => GridStatement.Insert,
                RowState.Updated => GridStatement.Update,
                RowState.Unchanged => null,
                var state => throw new InvalidOperationException(
                    $"行の操作 {state} に流す文が決まっていない（RowState に値を足したら、ここと店の規則を決める）"
                ),
            };

    /// <summary>保存が文を流す行の番号</summary>
    public int[] StatementRows() =>
        [.. Enumerable.Range(0, Rows.Count).Where(row => StatementOf(row) is not null)];

    /// <summary>新しい行か、この保存で外部キーを変える行が、同じ保存で消す行を指すか（保存は書く前に断る）</summary>
    public bool NamesDeletedRowAnew() =>
        Enumerable
            .Range(0, Rows.Count)
            .Any(row =>
                StatementOf(row) is GridStatement.Insert or GridStatement.Update
                && NamesDeletedRow(row)
                && (Rows[row].State == RowState.Added || Rows[row].Link != Rows[row].StoredLink)
            );

    /// <summary>残る行が、同じ保存で消す行を前から指しているか（行がどうなるかは、参照アクションが決める）</summary>
    public bool NamesDeletedRowFromBefore() =>
        Enumerable
            .Range(0, Rows.Count)
            .Any(row =>
                !IsDeleted(row)
                && NamesDeletedRow(row)
                && Rows[row].State != RowState.Added
                && Rows[row].Link == Rows[row].StoredLink
            );

    private bool NamesDeletedRow(int row) =>
        Rows[row].Link is var link and >= 0 && StatementOf(link) == GridStatement.Delete;

    /// <summary>行が書く名前の番号（保存先の名前は持ち主の番号、空いている名前は行の数より大きい番号）</summary>
    public int NameOf(int row) =>
        Rows[row].Name switch
        {
            GridName.Kept => row,
            GridName.Free => Rows.Count + row,
            _ => Rows[row].TakenFrom,
        };

    /// <summary>行が名前を書く綴り</summary>
    public GridSpelling SpellingOf(int row) =>
        Rows[row].Name == GridName.Taken ? TakenSpelling : GridSpelling.Same;

    /// <summary>消す行の、グラフの親でない外部キーの手元の値を、保存先の値へそろえた組</summary>
    public GridCase WithStoredLinksOfDeletedRows() =>
        new([
            .. Rows.Select(
                (row, index) => IsDeleted(index) ? row with { Link = row.StoredLink } : row
            ),
        ]);

    /// <summary>報告に書く 1 行の表記（行の番号は 1 から）</summary>
    public string Describe() =>
        string.Join(
            " / ",
            Rows.Select(
                (row, index) =>
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{index + 1}:{row.State} 親={Number(row.Above)}（元 {Number(row.StoredAbove)}） 名前={(row.Name == GridName.Taken ? $"{row.TakenFrom + 1} の名前" : row.Name.ToString())}"
                    )
                    + (
                        row.Link >= 0 || row.StoredLink >= 0
                            ? $" 参照={Number(row.Link)}（元 {Number(row.StoredLink)}）"
                            : ""
                    )
            )
        )
        + TakenSpelling switch
        {
            GridSpelling.Same => "",
            GridSpelling.OtherCase => " / 取る名前の綴り=大文字小文字違い",
            GridSpelling.TrailingSpace => " / 取る名前の綴り=末尾の空白違い",
            _ => throw new InvalidOperationException($"知らない綴り {TakenSpelling}"),
        };

    private static bool[] DeletedRows(IReadOnlyList<GridRow> rows)
    {
        var deleted = new bool[rows.Count];

        for (var row = 0; row < rows.Count; row++)
        {
            var above = rows[row].Above;
            deleted[row] = rows[row].State == RowState.Removed || (above >= 0 && deleted[above]);
        }

        return deleted;
    }

    private static string Number(int row) =>
        row < 0 ? "-" : (row + 1).ToString(CultureInfo.InvariantCulture);
}

/// <summary>保存が 1 行に流す文</summary>
internal enum GridStatement
{
    /// <summary>挿入</summary>
    Insert,

    /// <summary>更新</summary>
    Update,

    /// <summary>削除</summary>
    Delete,
}

/// <summary>店が文を受けたか、断ったならその理由</summary>
internal enum GridOutcome
{
    /// <summary>受けた</summary>
    Accepted,

    /// <summary>ほかの行が同じ名前を持っている</summary>
    DuplicateName,

    /// <summary>書く行が指す行が無い</summary>
    MissingReference,

    /// <summary>消す行をほかの行が指している</summary>
    StillReferenced,

    /// <summary>更新する行が無い</summary>
    MissingRow,

    /// <summary>どの文も受けたが、保存の後の行が、書いたはずの値を持たない（連鎖の削除で消えた・外部キーが NULL になった）</summary>
    Lost,
}

/// <summary>順の総当たりの組を作る</summary>
internal static class GraphSaveOrderGrid
{
    /// <summary>1 つの種が作る 4 行の組の数</summary>
    private const int CasesPerSeed = 500;

    /// <summary>
    /// 乱数で作る 4 行の組の種の数（普段 10・夜間 400・変数 <c>QUICKER_SAVE_ORDER_SEEDS</c>・1 種だけは <c>QUICKER_SAVE_ORDER_SEED</c>）
    /// </summary>
    public static SeedSettings Seeds { get; } =
        new("QUICKER_SAVE_ORDER_SEEDS", 10, 400, singleVariable: "QUICKER_SAVE_ORDER_SEED");

    /// <summary>種 1 つが作る 4 行の組</summary>
    public static IEnumerable<GridCase> CasesOf(int seed)
    {
        var random = new Random(seed);

        for (var index = 0; index < CasesPerSeed; index++)
        {
            yield return Draw(random, 4);
        }
    }

    /// <summary>種の指紋の要約（生成器が作った組だけを読む）</summary>
    public static string Summary(int seed) =>
        string.Join('\n', CasesOf(seed).Select(gridCase => gridCase.Describe()));

    /// <summary>行の数が <paramref name="count"/> の組を、作らない形の宣言に載せた形を除いて全部作る</summary>
    public static IEnumerable<GridCase> All(int count)
    {
        foreach (var rows in Trees([], count))
        {
            yield return new GridCase(rows);

            foreach (var linked in WithLink(rows))
            {
                yield return new GridCase(linked);
            }
        }
    }

    /// <summary>
    /// 消す行の名前を取る行の下へ、消す行の子が 2 つまで移る 4 行の組（移る子の数・深さ・消す行の並びの位置・取る行の操作の全部）
    /// </summary>
    /// <remarks>子が 2 つ移る形は 4 行要り、3 行までの全部には入らないので、普段の実行にも必ず入れる。</remarks>
    public static IEnumerable<GridCase> ChildrenMovingBelowTaker()
    {
        foreach (var deletedFirst in new[] { true, false })
        {
            var deleted = deletedFirst ? 0 : 3;
            var taker = deletedFirst ? 1 : 0;

            foreach (var takerState in new[] { RowState.Added, RowState.Updated })
            {
                foreach (var first in Children(taker, deleted))
                {
                    foreach (var secondAbove in new[] { taker, taker + 1 })
                    {
                        foreach (var second in Children(secondAbove, deleted))
                        {
                            GridRow deletion = new(RowState.Removed, -1, -1, GridName.Kept, -1);
                            GridRow taking = new(takerState, -1, -1, GridName.Taken, deleted);
                            yield return new GridCase(
                                deletedFirst
                                    ? [deletion, taking, first, second]
                                    : [taking, first, second, deletion]
                            );
                        }
                    }
                }
            }
        }

        // 移る子・ほかから来る子・新しい子
        static IEnumerable<GridRow> Children(int above, int deleted) =>
            [
                new(RowState.Updated, above, deleted, GridName.Kept, -1),
                new(RowState.Updated, above, -1, GridName.Kept, -1),
                new(RowState.Added, above, -1, GridName.Free, -1),
            ];
    }

    /// <summary>消す行への参照を持つ変更なしの行の名前を、新しい行と更新する行が取る 3 行の組（連鎖の削除だけが、取る名前を空ける）</summary>
    public static IEnumerable<GridCase> TakingNameOfCascadedRow()
    {
        foreach (var state in new[] { RowState.Added, RowState.Updated })
        {
            yield return new GridCase([
                new(state, -1, -1, GridName.Taken, 1),
                new(RowState.Unchanged, -1, -1, GridName.Kept, -1, 2, 2),
                new(RowState.Removed, -1, -1, GridName.Kept, -1),
            ]);
        }
    }

    /// <summary>
    /// 消す行への参照を持つ変更なしの行を指すのをやめ、もう 1 つの消す行の名前を取る行の 4 行の組（やめる外部キー × 名前の持ち主の並びの位置の全部）
    /// </summary>
    /// <remarks>名前を取る行は持ち主の削除を待つ。持ち主が後ろに並ぶと、変更なしの行を連鎖で消す削除が先に流れる。</remarks>
    public static IEnumerable<GridCase> LeavingCascadedRow()
    {
        foreach (var ownerLast in new[] { true, false })
        {
            var (deleted, owner) = ownerLast ? (1, 3) : (3, 1);

            foreach (var leavesLink in new[] { false, true })
            {
                GridRow deletion = new(RowState.Removed, -1, -1, GridName.Kept, -1);
                yield return new GridCase([
                    new(RowState.Unchanged, -1, -1, GridName.Kept, -1, deleted, deleted),
                    deletion,
                    new(
                        RowState.Updated,
                        -1,
                        leavesLink ? -1 : 0,
                        GridName.Taken,
                        owner,
                        StoredLink: leavesLink ? 0 : -1
                    ),
                    deletion,
                ]);
            }
        }
    }

    /// <summary>
    /// 互いを指す 2 つの消す行の片方を指すのをやめ、もう 1 つの消す行の名前を取る行の 4 行の組（やめる先 × やめる外部キー × 名前の持ち主の並びの位置の全部）
    /// </summary>
    public static IEnumerable<GridCase> LeavingRingOfDeletedRows()
    {
        foreach (var ownerLast in new[] { true, false })
        {
            var (first, second, taker, owner) = ownerLast ? (0, 1, 2, 3) : (1, 2, 3, 0);

            foreach (var left in new[] { first, second })
            {
                foreach (var leavesLink in new[] { false, true })
                {
                    var rows = new GridRow[4];
                    rows[first] = new(RowState.Removed, -1, -1, GridName.Kept, -1, second, second);
                    rows[second] = new(RowState.Removed, -1, -1, GridName.Kept, -1, first, first);
                    rows[owner] = new(RowState.Removed, -1, -1, GridName.Kept, -1);
                    rows[taker] = new(
                        RowState.Updated,
                        -1,
                        leavesLink ? -1 : left,
                        GridName.Taken,
                        owner,
                        StoredLink: leavesLink ? left : -1
                    );
                    yield return new GridCase(rows);
                }
            }
        }
    }

    /// <summary>
    /// 消す行が 2 つある 4 行の組（先に消す行の名前を取る行の操作と元の親 × もう 1 行の置き場所・元の親・名前 × 消す行の並びの位置の全部）
    /// </summary>
    public static IEnumerable<GridCase> MovingAwayFromTwoDeletedRows()
    {
        foreach (var deletedFirst in new[] { true, false })
        {
            var (deleted, other) = deletedFirst ? (0, 1) : (2, 3);
            var taker = deletedFirst ? 2 : 0;
            GridRow[] deletions =
            [
                new(RowState.Removed, -1, -1, GridName.Kept, -1),
                new(RowState.Removed, -1, -1, GridName.Kept, -1),
            ];
            GridRow[] takings =
            [
                new(RowState.Added, -1, -1, GridName.Taken, deleted),
                new(RowState.Updated, -1, -1, GridName.Taken, deleted),
                new(RowState.Updated, -1, deleted, GridName.Taken, deleted),
                new(RowState.Updated, -1, other, GridName.Taken, deleted),
            ];

            foreach (var taking in takings)
            {
                foreach (var above in new[] { -1, taker })
                {
                    foreach (var storedAbove in new[] { deleted, other })
                    {
                        GridRow[] moves =
                        [
                            new(RowState.Updated, above, storedAbove, GridName.Kept, -1),
                            new(RowState.Updated, above, storedAbove, GridName.Taken, other),
                        ];

                        foreach (var move in moves)
                        {
                            yield return new GridCase(
                                deletedFirst
                                    ? [.. deletions, taking, move]
                                    : [taking, move, .. deletions]
                            );
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// 名前を手放す行と、子が離れる消す行が別の 4 行の組（手放す行の操作 × 取る行の操作 × 離れる行の置き場所 × 離れる外部キー × 並びの全部）
    /// </summary>
    /// <remarks>
    /// 離れる行（更新）は、取る行の下か根にあり、グラフの親の外部キーか、親でない外部キーで消す行を指していた。
    /// 消す行を 2 つ並べた形（<see cref="MovingAwayFromTwoDeletedRows"/>）が置かない並びと、手放す行が更新する行の形を作る。
    /// </remarks>
    public static IEnumerable<GridCase> LeavingAnotherRowThanTheReleaser()
    {
        foreach (var positions in GraphSaveOrderGridTests.Permutations([0, 1, 2, 3]))
        {
            var (releaser, left, taker, leaver) = (
                positions[0],
                positions[1],
                positions[2],
                positions[3]
            );

            foreach (var releasing in new[] { RowState.Removed, RowState.Updated })
            {
                foreach (var taking in new[] { RowState.Added, RowState.Updated })
                {
                    // グラフの親は、先に並ぶ行だけ
                    foreach (var above in taker < leaver ? [taker, -1] : new[] { -1 })
                    {
                        foreach (var leavesLink in new[] { false, true })
                        {
                            var rows = new GridRow[4];
                            rows[releaser] = new(
                                releasing,
                                -1,
                                -1,
                                releasing == RowState.Removed ? GridName.Kept : GridName.Free,
                                -1
                            );
                            rows[left] = new(RowState.Removed, -1, -1, GridName.Kept, -1);
                            rows[taker] = new(taking, -1, -1, GridName.Taken, releaser);
                            rows[leaver] = new(
                                RowState.Updated,
                                above,
                                leavesLink ? -1 : left,
                                GridName.Kept,
                                -1,
                                StoredLink: leavesLink ? left : -1
                            );
                            yield return new GridCase(rows);
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// 消す行が保存先で指す別の消す行を、手元では指していない 4 行の組（指される行の並びの位置 × 消す行の置き場所と印 × 手元の外部キーの全部）
    /// </summary>
    /// <remarks>
    /// 消す行の手元の外部キーは DB へ届かないので、保存の答えは <see cref="GridCase.WithStoredLinksOfDeletedRows"/> の組と同じになる。
    /// 行は、保存先で指される消す行・変更なしの行・もう 1 つの消す行・手元の外部キーを書き換えて消す行の 4 つ。
    /// </remarks>
    public static IEnumerable<GridCase> DeletedRowsWithChangedLinks()
    {
        foreach (var referencedFirst in new[] { true, false })
        {
            var (referenced, unchanged, deleted) = referencedFirst ? (0, 1, 2) : (3, 0, 1);
            GridRow deletion = new(RowState.Removed, -1, -1, GridName.Kept, -1);
            GridRow kept = new(RowState.Unchanged, -1, -1, GridName.Kept, -1);
            GridRow[] placements =
            [
                new(RowState.Removed, -1, -1, GridName.Kept, -1),
                new(RowState.Removed, deleted, deleted, GridName.Kept, -1),
                new(RowState.Updated, deleted, deleted, GridName.Kept, -1),
            ];

            foreach (var placement in placements)
            {
                foreach (var link in new[] { -1, unchanged, deleted })
                {
                    var changed = placement with { Link = link, StoredLink = referenced };
                    yield return new GridCase(
                        referencedFirst
                            ? [deletion, kept, deletion, changed]
                            : [kept, deletion, changed, deletion]
                    );
                }
            }
        }
    }

    /// <summary>行の数が <paramref name="count"/> の組を 1 つ、乱数で作る（宣言に載せた形に当たれば引き直す）</summary>
    private static GridCase Draw(Random random, int count)
    {
        while (true)
        {
            var states = Enumerable
                .Range(0, count)
                .Select(_ => Pick(random, Enum.GetValues<RowState>()))
                .ToArray();
            var rows = new List<GridRow>();

            for (var index = 0; index < count; index++)
            {
                var options = RowsAt(states, rows, index).ToList();

                if (options.Count == 0)
                {
                    break;
                }

                rows.Add(Pick(random, options));
            }

            if (rows.Count < count || !IsBuilt(rows))
            {
                continue;
            }

            var linked = random.Next(2) == 0 ? [] : WithLink(rows).ToList();
            return new GridCase(linked.Count == 0 ? rows : Pick(random, linked));
        }
    }

    private static T Pick<T>(Random random, IReadOnlyList<T> values) =>
        values[random.Next(values.Count)];

    private static IEnumerable<IReadOnlyList<GridRow>> Trees(RowState[] states, int count)
    {
        if (states.Length < count)
        {
            foreach (var state in Enum.GetValues<RowState>())
            {
                foreach (var rows in Trees([.. states, state], count))
                {
                    yield return rows;
                }
            }

            yield break;
        }

        foreach (var rows in Extend([]))
        {
            yield return rows;
        }

        IEnumerable<IReadOnlyList<GridRow>> Extend(List<GridRow> rows)
        {
            if (rows.Count == count)
            {
                if (IsBuilt(rows))
                {
                    yield return rows.ToArray();
                }

                yield break;
            }

            foreach (var row in RowsAt(states, rows, rows.Count).ToList())
            {
                rows.Add(row);

                foreach (var full in Extend(rows))
                {
                    yield return full;
                }

                rows.RemoveAt(rows.Count - 1);
            }
        }
    }

    /// <summary>先の行 <paramref name="rows"/> の次に置ける行</summary>
    private static IEnumerable<GridRow> RowsAt(
        RowState[] states,
        IReadOnlyList<GridRow> rows,
        int index
    )
    {
        var state = states[index];
        int[] stored =
        [
            .. Enumerable
                .Range(0, states.Length)
                .Where(row => row != index && states[row] != RowState.Added),
        ];

        for (var above = -1; above < index; above++)
        {
            foreach (var (name, takenFrom) in Names())
            {
                foreach (var storedAbove in StoredAbove(above))
                {
                    yield return new GridRow(state, above, storedAbove, name, takenFrom);
                }
            }
        }

        IEnumerable<(GridName Name, int TakenFrom)> Names()
        {
            if (state != RowState.Added)
            {
                yield return (GridName.Kept, -1);
            }

            if (state == RowState.Unchanged)
            {
                yield break;
            }

            yield return (GridName.Free, -1);

            // 消す行の書く名前は DB へ届かないので、値を変えたか（Free）だけを水準にする
            if (state == RowState.Removed)
            {
                yield break;
            }

            foreach (var owner in stored)
            {
                if (rows.All(row => row.TakenFrom != owner))
                {
                    yield return (GridName.Taken, owner);
                }
            }
        }

        IEnumerable<int> StoredAbove(int above) =>
            state switch
            {
                RowState.Added => [-1],
                // 変更なしの行の値は保存先と同じ
                RowState.Unchanged => above < 0 || states[above] != RowState.Added ? [above] : [],
                _ => [-1, .. stored],
            };
    }

    /// <summary>1 行だけに、グラフの親でない外部キーを持たせた形（指す先を変える・変えない・外す）</summary>
    private static IEnumerable<IReadOnlyList<GridRow>> WithLink(IReadOnlyList<GridRow> rows)
    {
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];

            for (var storedLink = -1; storedLink < rows.Count; storedLink++)
            {
                if (
                    storedLink == index
                    || (storedLink >= 0 && (!row.IsStored || !rows[storedLink].IsStored))
                )
                {
                    continue;
                }

                for (var link = -1; link < rows.Count; link++)
                {
                    if (
                        link == index
                        || (link < 0 && storedLink < 0)
                        // 変更なしの行と消す行は、保存先の値のまま（手元で変えた消す行は DeletedRowsWithChangedLinks が作る）
                        || (
                            row.State is RowState.Unchanged or RowState.Removed
                            && link != storedLink
                        )
                    )
                    {
                        continue;
                    }

                    var linked = rows.ToArray();
                    linked[index] = row with { Link = link, StoredLink = storedLink };
                    yield return linked;
                }
            }
        }
    }

    /// <summary>作る形か（保存先の親子が輪になる形は作らない）</summary>
    private static bool IsBuilt(IReadOnlyList<GridRow> rows)
    {
        for (var index = 0; index < rows.Count; index++)
        {
            var steps = 0;

            for (var at = index; at >= 0; at = rows[at].StoredAbove)
            {
                if (steps++ > rows.Count)
                {
                    return false;
                }
            }
        }

        return true;
    }
}

/// <summary>
/// 文を 1 つずつ受ける小さい店（一意な名前・2 本の外部キー・参照先を消したときの規則だけを持つ）
/// </summary>
/// <remarks>
/// 製品の順の計算（<see cref="GraphSavePlan"/>）を一切呼ばない。規則は実物の SQLite と突き合わせる
/// （<see cref="GraphSaveOrderGridTests.Store_AnswersLikeSqlite"/>）。
/// </remarks>
internal sealed class GridStore
{
    private readonly GridCase _case;
    private readonly GridForeignKeyRule _rule;
    private readonly bool[] _exists;
    private readonly int[] _name;
    private readonly int[] _above;
    private readonly int[] _link;

    /// <summary>保存の前の行を入れた店を作る</summary>
    public GridStore(GridCase gridCase, GridForeignKeyRule rule)
    {
        var rows = gridCase.Rows;
        _case = gridCase;
        _rule = rule;
        _exists = [.. rows.Select(row => row.IsStored)];
        _name = [.. Enumerable.Range(0, rows.Count)];
        _above = [.. rows.Select(row => row.StoredAbove)];
        _link = [.. rows.Select(row => row.StoredLink)];
    }

    /// <summary>順に文を流し、最初に断られた文の番号と理由を返す（全部受けたら、保存の後の行まで確かめる）</summary>
    public static (GridOutcome Outcome, int Row) Run(
        GridCase gridCase,
        GridForeignKeyRule rule,
        IReadOnlyList<int> order
    )
    {
        var store = new GridStore(gridCase, rule);

        foreach (var row in order)
        {
            if (store.Execute(row) is var outcome and not GridOutcome.Accepted)
            {
                return (outcome, row);
            }
        }

        foreach (var row in order)
        {
            if (!store.HoldsWhatWasWritten(row))
            {
                return (GridOutcome.Lost, row);
            }
        }

        return (GridOutcome.Accepted, -1);
    }

    /// <summary>保存が行に流す文を 1 つ流す</summary>
    public GridOutcome Execute(int row)
    {
        var statement =
            _case.StatementOf(row)
            ?? throw new InvalidOperationException("文を流さない行を順に入れている");

        if (statement == GridStatement.Delete)
        {
            return Delete(row);
        }

        if (statement == GridStatement.Update && !_exists[row])
        {
            return GridOutcome.MissingRow;
        }

        var name = _case.NameOf(row);

        for (var other = 0; other < _exists.Length; other++)
        {
            if (other != row && _exists[other] && _name[other] == name)
            {
                return GridOutcome.DuplicateName;
            }
        }

        var written = _case.Rows[row];

        if (!IsNullOrStored(written.Above) || !IsNullOrStored(written.Link))
        {
            return GridOutcome.MissingReference;
        }

        _exists[row] = true;
        _name[row] = name;
        _above[row] = written.Above;
        _link[row] = written.Link;
        return GridOutcome.Accepted;

        // 自分を指す新しい行は、その文が自分を入れるので受ける
        bool IsNullOrStored(int target) => target < 0 || target == row || _exists[target];
    }

    /// <summary>店の答えを、SQLite が見分ける種類へ畳む（外部キーの断りは向きを分けない）</summary>
    public static string Fold(GridOutcome outcome) =>
        outcome switch
        {
            GridOutcome.Accepted => "accepted",
            GridOutcome.DuplicateName => "unique",
            GridOutcome.MissingReference or GridOutcome.StillReferenced => "foreign-key",
            GridOutcome.MissingRow => "no-row",
            _ => throw new InvalidOperationException($"文の答えでない {outcome}"),
        };

    /// <summary>店の行（番号・名前・親・参照）を番号の順に書く</summary>
    public string Dump() =>
        string.Join(
            " ",
            Enumerable
                .Range(0, _exists.Length)
                .Where(row => _exists[row])
                .Select(row =>
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{row}:{_name[row]}:{_above[row]}:{_link[row]}"
                    )
                )
        );

    /// <summary>保存の後の行が、保存の書いた値を持つか（消した行は無いか）</summary>
    private bool HoldsWhatWasWritten(int row)
    {
        if (_case.IsDeleted(row))
        {
            return !_exists[row];
        }

        var written = _case.Rows[row];
        return _exists[row]
            && _name[row] == _case.NameOf(row)
            && _above[row] == written.Above
            && _link[row] == written.Link;
    }

    /// <summary>行を消す（無い行を消す文は、何もせずに受ける）</summary>
    private GridOutcome Delete(int row)
    {
        if (!_exists[row])
        {
            return GridOutcome.Accepted;
        }

        _exists[row] = false;

        for (var other = 0; other < _exists.Length; other++)
        {
            if (!_exists[other] || (_above[other] != row && _link[other] != row))
            {
                continue;
            }

            switch (_rule)
            {
                case GridForeignKeyRule.NoAction:
                    _exists[row] = true;
                    return GridOutcome.StillReferenced;
                case GridForeignKeyRule.Cascade:
                    Delete(other);
                    break;
                case GridForeignKeyRule.SetNull:
                    _above[other] = _above[other] == row ? -1 : _above[other];
                    _link[other] = _link[other] == row ? -1 : _link[other];
                    break;
                default:
                    throw new InvalidOperationException($"知らない規則 {_rule}");
            }
        }

        return GridOutcome.Accepted;
    }
}

/// <summary>網の表の行（一意な名前・子の並びを作る外部キー・子の並びにしない外部キー）</summary>
[Table("grid_rows")]
[UniqueConstraint("Name", Name = "UQ_grid_rows_name")]
internal sealed class GridEntity : EntityBaseCore
{
    [Key]
    [Column("row_id")]
    public int RowId { get; set; }

    [Column("name")]
    public string? Name { get; set; }

    [Column("above_id")]
    public int? AboveId { get; set; }

    [Column("link_id")]
    public int? LinkId { get; set; }

    [NavigationReference("grid_rows", "row_id", "grid_rows", "above_id", true, true, false)]
    public List<GridEntity> Below { get; set; } = [];

    [NavigationReference("grid_rows", "row_id", "grid_rows", "above_id", false, false, true)]
    public GridEntity? Above { get; set; }

    [NavigationReference("grid_rows", "row_id", "grid_rows", "link_id", false, false, true)]
    public GridEntity? Link { get; set; }
}

/// <summary>製品の <see cref="GraphSavePlan"/> に 1 組の保存を計画させ、保存が文を流す順を読む</summary>
/// <remarks>
/// 保存と同じ入口を通す（<see cref="PlannedSave"/>）。実装先の保存がこの順に書くことは
/// <see cref="GraphSaveOrderGridBackendTests"/> が After の順で突き合わせる。
/// </remarks>
internal static class GridPlan
{
    /// <summary>組の行をエンティティのグラフに組み、根を並びの順に返す（行の番号は 1 から）</summary>
    public static GridEntity[] RootsOf(GridCase gridCase)
    {
        var entities = gridCase
            .Rows.Select(
                (row, index) =>
                    new GridEntity
                    {
                        RowId = index + 1,
                        Name = NameText(gridCase.NameOf(index), gridCase.SpellingOf(index)),
                        AboveId = KeyOrNull(row.Above),
                        LinkId = KeyOrNull(row.Link),
                        RowState = row.State,
                    }
            )
            .ToArray();

        for (var index = 0; index < entities.Length; index++)
        {
            if (gridCase.Rows[index].Above is var above and >= 0)
            {
                entities[above].Below.Add(entities[index]);
            }
        }

        return [.. entities.Where((_, index) => gridCase.Rows[index].Above < 0)];
    }

    /// <summary>保存が文を流す行の番号を、流す順に並べる</summary>
    public static IReadOnlyList<int> OrderOf(GridCase gridCase) =>
        [
            .. PlannedSave
                .OrderOf(RootsOf(gridCase), request => StoredValuesOf(gridCase, request))
                .Select(row => ((GridEntity)row).RowId - 1),
        ];

    /// <summary>計画が、同じ保存で消す行への参照を断った文か</summary>
    public static bool IsRefusedReference(InvalidOperationException thrown) =>
        thrown.Message.StartsWith("The graph cannot be saved: ", StringComparison.Ordinal)
        && thrown.Message.Contains("which the same save deletes", StringComparison.Ordinal);

    /// <summary>流す順に並べる（計画が、同じ保存で消す行への参照を断ったら <c>null</c>）</summary>
    public static IReadOnlyList<int>? OrderOrRefusalOf(GridCase gridCase)
    {
        try
        {
            return OrderOf(gridCase);
        }
        catch (InvalidOperationException ex) when (IsRefusedReference(ex))
        {
            return null;
        }
    }

    /// <summary>計画が読む、保存先の行の値</summary>
    private static object?[] StoredValuesOf(GridCase gridCase, GraphSavePlan.StoredRow request)
    {
        var row = ((GridEntity)request.Row).RowId - 1;
        var stored = gridCase.Rows[row];

        return
        [
            .. request.Properties.Select(property =>
                property.Name switch
                {
                    nameof(GridEntity.Name) => (object?)NameText(row),
                    nameof(GridEntity.AboveId) => KeyOrNull(stored.StoredAbove),
                    nameof(GridEntity.LinkId) => KeyOrNull(stored.StoredLink),
                    var name => throw new InvalidOperationException(
                        $"保存先の値を知らない列 {name}"
                    ),
                }
            ),
        ];
    }

    private static int? KeyOrNull(int row) => row < 0 ? null : row + 1;

    /// <summary>名前の番号を、行に書く文字へ直す</summary>
    public static string NameText(int name, GridSpelling spelling = GridSpelling.Same) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{(spelling == GridSpelling.OtherCase ? 'N' : 'n')}{name}{(spelling == GridSpelling.TrailingSpace ? " " : "")}"
        );
}

/// <summary>保存が Before を呼ぶ順について、docs が約束すること</summary>
/// <remarks>書く順とは別の約束なので、計画（<see cref="GridPlan"/>）を通さず、組の形だけから確かめる。</remarks>
internal static class GridBeforeOrder
{
    /// <summary>約束に合わない所（無ければ <c>null</c>）</summary>
    /// <param name="before">Before が呼ばれた行（呼ばれた順）</param>
    /// <param name="written">文を流す行（順は見ない）</param>
    /// <param name="aboveOf">グラフの親の番号（-1 は根）</param>
    /// <param name="isDeleted">行を消すか</param>
    public static string? ProblemOf(
        IReadOnlyList<int> before,
        IReadOnlyList<int> written,
        Func<int, int> aboveOf,
        Func<int, bool> isDeleted
    )
    {
        if (!before.Order().SequenceEqual(written.Order()))
        {
            return "文を流す行に 1 回ずつ呼ばれない";
        }

        if (before.SkipWhile(row => !isDeleted(row)).Any(row => !isDeleted(row)))
        {
            return "削除が後でない";
        }

        var placeOf = before.Select((row, index) => (row, index)).ToDictionary();

        foreach (var row in before)
        {
            // 間に変更の無い行を挟む先祖とも比べる
            for (var above = aboveOf(row); above >= 0; above = aboveOf(above))
            {
                if (
                    placeOf.TryGetValue(above, out var place)
                    && isDeleted(above) == isDeleted(row)
                    && place < placeOf[row] == isDeleted(row)
                )
                {
                    return isDeleted(row) ? "削除で子が先でない" : "親が先でない";
                }
            }
        }

        return null;
    }
}
