using System.Collections.Generic;
using System.Linq;

namespace QuickER.Services;

/// <summary>木の整列が見る 1 本の線（表の番号の組）</summary>
/// <param name="Parent">親（参照される側）の表の番号</param>
/// <param name="Child">子（外部キーを持つ側）の表の番号</param>
/// <param name="IsParentCertain">親子が決まる線か（多対多は決まらない）</param>
internal readonly record struct TreeLine(int Parent, int Child, bool IsParentCertain);

/// <summary>親を子より上の段に置く階層の配置を計算する</summary>
/// <remarks>
/// <para>
/// 表の番号と大きさだけを受け取り、左上の座標を返す（ViewModel を読まず、書かない）。乱数も時間による打ち切りも
/// 使わないので、同じ入力なら結果は同じになる。
/// </para>
/// <para>
/// 循環と自己参照を除き、親は必ず子より上の段になる。自己参照を除くどの線も、両端は違う段になる。
/// </para>
/// </remarks>
internal sealed class TreeLayout
{
    /// <summary>折り返しの有無に関わらず 1 段に並べてよい表の数</summary>
    private const int MinTablesPerRow = 8;

    /// <summary>1 段の表の上限の係数（塊の表の数の平方根に掛ける）</summary>
    private const double WrapRatio = 2;

    /// <summary>段の中の並びを直す往復の最大回数</summary>
    private const int MaxOrderSweeps = 8;

    /// <summary>横の位置を寄せる往復の回数</summary>
    private const int AlignSweeps = 8;

    /// <summary>隣り合う通り道の間隔 (px)</summary>
    private const double LaneGap = 20;

    /// <summary>段を飛び越す線の重み（隣の段への線を 1 とする。大きいほど通り道が線に近づき、表が線を避ける）</summary>
    private const double LaneWeight = 8;

    /// <summary>1 つの塊で取る通り道の数の上限（超える塊では 1 本も取らない）</summary>
    /// <remarks>
    /// 通り道の数は「線の数 × 飛び越す段の数」で増え、所要時間はほぼ比例する。上限は時間でなく数なので、同じ図なら結果は同じになる。
    /// 普通の図は遠く及ばない（1,100 表・1,374 本の図で約 8,000）。
    /// </remarks>
    private const int MaxLanes = 100_000;

    /// <summary>つながりの塊を横に詰めるときの、面積から決める幅の係数</summary>
    private const double PackAspect = 1.5;

    private readonly IReadOnlyList<(double Width, double Height)> _sizes;
    private readonly double _gapX;
    private readonly double _gapY;

    /// <summary>表の番号 → すぐ下へ線の延びる表（向きをそろえた線。循環を持たない）</summary>
    private readonly List<int>[] _lower;

    /// <summary>表の番号 → すぐ上から線の来る表</summary>
    private readonly List<int>[] _upper;

    private TreeLayout(IReadOnlyList<(double Width, double Height)> sizes, double gapX, double gapY)
    {
        _sizes = sizes;
        _gapX = gapX;
        _gapY = gapY;
        _lower = NewLists(sizes.Count);
        _upper = NewLists(sizes.Count);
    }

    /// <summary>配置を計算する</summary>
    /// <param name="sizes">表の大きさ（番号順）</param>
    /// <param name="lines">線（図の並びの順。自己参照と重複を含んでよい）</param>
    /// <param name="gapX">表どうしの横の間隔</param>
    /// <param name="gapY">段どうしの縦の間隔</param>
    /// <param name="margin">左上の余白</param>
    /// <returns>表の左上の座標（番号順）</returns>
    public static (double X, double Y)[] Compute(
        IReadOnlyList<(double Width, double Height)> sizes,
        IReadOnlyList<TreeLine> lines,
        double gapX,
        double gapY,
        double margin
    )
    {
        var layout = new TreeLayout(sizes, gapX, gapY);
        layout.OrientLines(lines);

        var blocks = layout.SplitIntoBlocks().Select(layout.ArrangeBlock).ToList();

        return layout.PackBlocks(blocks, margin);
    }

    /// <summary>線の向きを上から下へそろえ、循環の無い上下関係にする</summary>
    /// <remarks>
    /// <para>
    /// 線を図の並びの順に採り、足すと循環になる線（子から親へもう下りられる線）だけを逆向きにする。逆にした線の両端も
    /// 違う段になる。
    /// </para>
    /// <para>
    /// 親子が決まらない線は、決まる線を全部採ってから足す。先に足すと、決まる線の親が子の下に来る。
    /// </para>
    /// </remarks>
    private void OrientLines(IReadOnlyList<TreeLine> lines)
    {
        var seen = new HashSet<(int, int)>();
        var visited = new int[_sizes.Count];
        var stamp = 0;

        foreach (var line in lines.OrderBy(line => line.IsParentCertain ? 0 : 1))
        {
            var (parent, child) = (line.Parent, line.Child);

            if (parent == child)
            {
                continue;
            }

            // 同じ 2 表の間の線は 1 本にまとめる（逆向きの 2 本目は 2 表の循環なので、先の線に従う）
            if (!seen.Add((Math.Min(parent, child), Math.Max(parent, child))))
            {
                continue;
            }

            if (CanDescend(child, parent, visited, ++stamp))
            {
                (parent, child) = (child, parent);
            }

            _lower[parent].Add(child);
            _upper[child].Add(parent);
        }
    }

    /// <summary>上から下への線だけで <paramref name="from"/> から <paramref name="to"/> へ着けるか</summary>
    private bool CanDescend(int from, int to, int[] visited, int stamp)
    {
        // 行き先に上からの線が 1 本も無ければ着けない（親を持たない表が親になる線の多くをここで終える）
        if (_upper[to].Count == 0)
        {
            return false;
        }

        var stack = new Stack<int>();
        stack.Push(from);
        visited[from] = stamp;

        while (stack.Count > 0)
        {
            foreach (var next in _lower[stack.Pop()])
            {
                if (next == to)
                {
                    return true;
                }

                if (visited[next] != stamp)
                {
                    visited[next] = stamp;
                    stack.Push(next);
                }
            }
        }

        return false;
    }

    /// <summary>つながりごとの表の塊へ分ける（図の並びの順。塊の中は最初の表から幅優先でたどった順）</summary>
    private List<List<int>> SplitIntoBlocks()
    {
        var visited = new bool[_sizes.Count];
        var connected = new List<List<int>>();
        var isolated = new List<List<int>>();

        for (var root = 0; root < _sizes.Count; root++)
        {
            if (visited[root])
            {
                continue;
            }

            var members = new List<int> { root };
            visited[root] = true;

            for (var head = 0; head < members.Count; head++)
            {
                foreach (var next in _upper[members[head]].Concat(_lower[members[head]]))
                {
                    if (!visited[next])
                    {
                        visited[next] = true;
                        members.Add(next);
                    }
                }
            }

            (members.Count == 1 ? isolated : connected).Add(members);
        }

        return [.. connected, .. isolated];
    }

    /// <summary>塊の中の表の段を決める（番号 → 段。段は 0 から）</summary>
    /// <remarks>
    /// 段は、上の表からの最も長い経路の長さ。親を持たない表は最も上の子のすぐ上まで下げる。一番上に残すと、下の段からだけ
    /// 参照されるマスタが上に集まり、長い線が増える。
    /// </remarks>
    private Dictionary<int, int> AssignRows(List<int> members)
    {
        var rowOf = members.ToDictionary(table => table, _ => 0);
        var waiting = members.ToDictionary(table => table, table => _upper[table].Count);
        var ready = new Queue<int>(members.Where(table => _upper[table].Count == 0));

        while (ready.TryDequeue(out var table))
        {
            foreach (var child in _lower[table])
            {
                rowOf[child] = Math.Max(rowOf[child], rowOf[table] + 1);

                if (--waiting[child] == 0)
                {
                    ready.Enqueue(child);
                }
            }
        }

        foreach (var table in members.Where(t => _upper[t].Count == 0 && _lower[t].Count > 0))
        {
            rowOf[table] = _lower[table].Min(child => rowOf[child]) - 1;
        }

        return rowOf;
    }

    /// <summary>段ごとの表の一覧を作り、表の多い段を続く複数の段へ割る</summary>
    private List<List<int>> BuildRows(List<int> members)
    {
        var rowOf = AssignRows(members);
        var limit = Math.Max(
            MinTablesPerRow,
            (int)Math.Ceiling(WrapRatio * Math.Sqrt(members.Count))
        );
        var rows = new List<List<int>>();

        foreach (var row in members.GroupBy(table => rowOf[table]).OrderBy(group => group.Key))
        {
            var tables = row.ToList();
            var parts = (tables.Count - 1) / limit + 1;

            for (var part = 0; part < parts; part++)
            {
                var from = tables.Count * part / parts;
                rows.Add(tables[from..(tables.Count * (part + 1) / parts)]);
            }
        }

        return rows;
    }

    /// <summary>1 つの塊を組み、塊の左上を原点とする座標を決める</summary>
    private Block ArrangeBlock(List<int> members)
    {
        var tableRows = BuildRows(members);
        var nodes = new List<Node>();
        var rows = tableRows.Select(_ => new List<Node>()).ToList();
        var nodeOf = new Dictionary<int, Node>();

        for (var row = 0; row < tableRows.Count; row++)
        {
            foreach (var table in tableRows[row])
            {
                var node = new Node(table, row, _sizes[table].Width);
                nodeOf[table] = node;
                rows[row].Add(node);
            }
        }

        var lines = members
            .SelectMany(table => _lower[table].Select(child => (nodeOf[table], nodeOf[child])))
            .ToList();
        var lanes = lines.Sum(line => (long)(line.Item2.Row - line.Item1.Row - 1));
        var reserveLanes = lanes <= MaxLanes;

        foreach (var (upper, lower) in lines)
        {
            Connect(upper, lower, rows, reserveLanes);
        }

        SortRows(rows);

        foreach (var row in rows)
        {
            Pack(row);
        }

        AlignRows(rows);

        return ToBlock(rows);
    }

    /// <summary>上下の表をつなぐ。段を飛び越すなら、間の段ごとに通り道を置いてつなぐ（通り道を取るとき）</summary>
    private void Connect(Node upper, Node lower, List<List<Node>> rows, bool reserveLanes)
    {
        var previous = upper;
        var weight = reserveLanes && lower.Row - upper.Row > 1 ? LaneWeight : 1;

        if (reserveLanes)
        {
            for (var row = upper.Row + 1; row < lower.Row; row++)
            {
                var lane = new Node(Node.Lane, row, 0);
                rows[row].Add(lane);
                Link(previous, lane, weight);
                previous = lane;
            }
        }

        Link(previous, lower, weight);
    }

    private static void Link(Node upper, Node lower, double weight)
    {
        upper.Lower.Add((lower, weight));
        lower.Upper.Add((upper, weight));
    }

    /// <summary>段の中の並びを、つながる相手の並びの平均の順にそろえて交差を減らす（バリセンタ法）</summary>
    /// <remarks>
    /// 上から下・下から上の往復を、交差が無くなるか、並びが変わらなくなるか、上限の回数まで繰り返し、途中で交差が
    /// 最も少なかった並びを採る（往復のたびに必ず減るわけではないため）。
    /// </remarks>
    private static void SortRows(List<List<Node>> rows)
    {
        foreach (var row in rows)
        {
            Renumber(row);
        }

        var best = rows.Select(row => row.ToArray()).ToList();
        var fewest = CountCrossings(rows);

        for (var sweep = 0; sweep < MaxOrderSweeps && fewest > 0; sweep++)
        {
            var changed = false;

            for (var row = 1; row < rows.Count; row++)
            {
                changed |= SortRow(rows[row], node => node.Upper);
            }

            KeepIfFewer();

            for (var row = rows.Count - 2; row >= 0; row--)
            {
                changed |= SortRow(rows[row], node => node.Lower);
            }

            KeepIfFewer();

            if (!changed)
            {
                break;
            }
        }

        for (var row = 0; row < rows.Count; row++)
        {
            rows[row].Clear();
            rows[row].AddRange(best[row]);
        }

        void KeepIfFewer()
        {
            var crossings = CountCrossings(rows);

            if (crossings < fewest)
            {
                fewest = crossings;
                best = rows.Select(row => row.ToArray()).ToList();
            }
        }
    }

    /// <summary>隣り合う段の間の線の交差の数を、段の中の並びの番号だけから数える</summary>
    /// <remarks>
    /// 上の端を左から順に見て、下の端がもっと右にある線を累計の木（Fenwick tree）で数える。線の数を n として n log n。
    /// </remarks>
    private static long CountCrossings(List<List<Node>> rows)
    {
        var size = rows.Max(row => row.Count);
        var total = 0L;

        for (var row = 0; row + 1 < rows.Count; row++)
        {
            var tree = new int[size + 1];
            var seen = 0;

            foreach (var node in rows[row])
            {
                foreach (var (lower, _) in node.Lower)
                {
                    total += seen;

                    for (var i = lower.Order + 1; i > 0; i -= i & -i)
                    {
                        total -= tree[i];
                    }
                }

                foreach (var (lower, _) in node.Lower)
                {
                    seen++;

                    for (var i = lower.Order + 1; i < tree.Length; i += i & -i)
                    {
                        tree[i]++;
                    }
                }
            }
        }

        return total;
    }

    /// <summary>1 つの段を並べ替える（変わったら真。つながる相手の無いものは今の位置のまま）</summary>
    private static bool SortRow(
        List<Node> row,
        Func<Node, List<(Node Node, double Weight)>> linksOf
    )
    {
        foreach (var node in row)
        {
            var links = linksOf(node);
            var sum = 0.0;

            foreach (var (other, _) in links)
            {
                sum += other.Order;
            }

            node.SortKey = links.Count > 0 ? sum / links.Count : node.Order;
        }

        var sorted = row.OrderBy(node => node.SortKey).ToList();
        var changed = !sorted.SequenceEqual(row);
        row.Clear();
        row.AddRange(sorted);
        Renumber(row);

        return changed;
    }

    private static void Renumber(List<Node> row)
    {
        for (var i = 0; i < row.Count; i++)
        {
            row[i].Order = i;
        }
    }

    /// <summary>隣り合う 2 つの中心の最小の距離</summary>
    /// <remarks>通り道は表どうしの間隔の真ん中を通るので、1 本なら段の幅は増えない。</remarks>
    private double Separation(Node left, Node right) =>
        (left.Width + right.Width) / 2
        + (left.IsLane, right.IsLane) switch
        {
            (true, true) => LaneGap,
            (false, false) => _gapX,
            _ => _gapX / 2,
        };

    /// <summary>段を左から最小の間隔で詰める</summary>
    private void Pack(List<Node> row)
    {
        for (var i = 0; i < row.Count; i++)
        {
            row[i].Center =
                i == 0 ? row[i].Width / 2 : row[i - 1].Center + Separation(row[i - 1], row[i]);
        }
    }

    /// <summary>並びと間隔を守ったまま、横の位置をつながる相手の中心の平均へ寄せる</summary>
    /// <remarks>
    /// 1 段ずつ、ほかの段を止めて線の横のずれの 2 乗和（重みつき）を最小にする。どの 1 段を直しても和は増えない。
    /// </remarks>
    private void AlignRows(List<List<Node>> rows)
    {
        for (var sweep = 0; sweep < AlignSweeps; sweep++)
        {
            for (var row = 0; row < rows.Count; row++)
            {
                AlignRow(rows[row]);
            }

            for (var row = rows.Count - 2; row >= 0; row--)
            {
                AlignRow(rows[row]);
            }
        }
    }

    /// <summary>1 つの段の横の位置を決める（順序つきの最小二乗。隣と重なる組をまとめていく）</summary>
    private void AlignRow(List<Node> row)
    {
        var groups = new List<(double Mean, double Weight, int Count)>(row.Count);
        var offsets = new double[row.Count];

        for (var i = 0; i < row.Count; i++)
        {
            offsets[i] = i == 0 ? 0 : offsets[i - 1] + Separation(row[i - 1], row[i]);

            var sum = 0.0;
            var weight = 0.0;

            foreach (var (other, linkWeight) in row[i].Upper)
            {
                sum += other.Center * linkWeight;
                weight += linkWeight;
            }

            foreach (var (other, linkWeight) in row[i].Lower)
            {
                sum += other.Center * linkWeight;
                weight += linkWeight;
            }

            // つながる相手が無い（塊が 1 表だけの）ときは今の位置に置く
            var group =
                weight > 0
                    ? (Mean: sum / weight - offsets[i], Weight: weight, Count: 1)
                    : (Mean: row[i].Center - offsets[i], Weight: 1.0, Count: 1);

            while (groups.Count > 0 && groups[^1].Mean > group.Mean)
            {
                var last = groups[^1];
                var total = last.Weight + group.Weight;
                group = (
                    (last.Mean * last.Weight + group.Mean * group.Weight) / total,
                    total,
                    last.Count + group.Count
                );
                groups.RemoveAt(groups.Count - 1);
            }

            groups.Add(group);
        }

        var index = 0;

        foreach (var (mean, _, count) in groups)
        {
            for (var i = 0; i < count; i++, index++)
            {
                row[index].Center = mean + offsets[index];
            }
        }
    }

    /// <summary>段の高さを積んで、塊の左上を原点とする座標にする</summary>
    private Block ToBlock(List<List<Node>> rows)
    {
        var tables = rows.SelectMany(row => row).Where(node => !node.IsLane).ToList();
        var left = tables.Min(node => node.Left);
        var positions = new List<(int Table, double X, double Y)>(tables.Count);
        var y = 0.0;

        foreach (var row in rows)
        {
            var height = 0.0;

            foreach (var node in row.Where(node => !node.IsLane))
            {
                positions.Add((node.Table, node.Left - left, y));
                height = Math.Max(height, _sizes[node.Table].Height);
            }

            y += height + _gapY;
        }

        return new Block(positions, tables.Max(node => node.Right) - left, y - _gapY);
    }

    /// <summary>塊を左から詰め、幅を超えたら次の行へ送る</summary>
    private (double X, double Y)[] PackBlocks(List<Block> blocks, double margin)
    {
        var result = new (double X, double Y)[_sizes.Count];

        if (blocks.Count == 0)
        {
            return result;
        }

        var area = blocks.Sum(block => (block.Width + _gapX) * (block.Height + _gapY));
        var limit = Math.Max(blocks.Max(block => block.Width), PackAspect * Math.Sqrt(area));
        var x = 0.0;
        var y = 0.0;
        var shelfHeight = 0.0;

        foreach (var block in blocks)
        {
            if (x > 0 && x + block.Width > limit)
            {
                x = 0;
                y += shelfHeight + _gapY;
                shelfHeight = 0;
            }

            foreach (var (table, left, top) in block.Positions)
            {
                result[table] = (margin + x + left, margin + y + top);
            }

            x += block.Width + _gapX;
            shelfHeight = Math.Max(shelfHeight, block.Height);
        }

        return result;
    }

    private static List<int>[] NewLists(int count) =>
        Enumerable.Range(0, count).Select(_ => new List<int>()).ToArray();

    /// <summary>組み終えた塊（表の番号と、塊の左上を原点とする左上の座標）</summary>
    private sealed record Block(
        List<(int Table, double X, double Y)> Positions,
        double Width,
        double Height
    );

    /// <summary>段に並ぶもの（表か、段を飛び越す線の通り道）</summary>
    private sealed class Node(int table, int row, double width)
    {
        /// <summary>通り道を表す表の番号</summary>
        public const int Lane = -1;

        public int Table { get; } = table;

        public int Row { get; } = row;

        public double Width { get; } = width;

        public bool IsLane => Table == Lane;

        /// <summary>すぐ上の段でつながる相手</summary>
        public List<(Node Node, double Weight)> Upper { get; } = [];

        /// <summary>すぐ下の段でつながる相手</summary>
        public List<(Node Node, double Weight)> Lower { get; } = [];

        /// <summary>段の中の並びの番号</summary>
        public int Order { get; set; }

        /// <summary>並べ替えの基準（つながる相手の並びの平均）</summary>
        public double SortKey { get; set; }

        /// <summary>中心の横の位置</summary>
        public double Center { get; set; }

        public double Left => Center - Width / 2;

        public double Right => Center + Width / 2;
    }
}
