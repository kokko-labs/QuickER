using QuickER.Services;

namespace QuickER.Tests.Gui.Services;

/// <summary>
/// 自動整列の行：格子・階層・力学モデルの配置の指標（交差・軸整列・占有面積・孤立表の近さ・正規化）。
/// 「決定的」「矩形が重ならない」「全件配置」は共通の性質が同じ入力で受けるので、行に指標を書かない
/// </summary>
internal static partial class AutoLayoutScenarioRows
{
    /// <summary>表の左上座標の最小値（<c>AutoLayoutService</c> の Margin）</summary>
    private const double Margin = 40;

    /// <summary>格子・階層・力学モデルの配置の行</summary>
    private static IEnumerable<LayoutRow> ServiceRows()
    {
        // 格子（リレーション考慮）
        yield return Row(
                "grid-removes-crossings-crossing-diagonals-4",
                "LayoutGrid(リレーション考慮): 交差するリレーションが解消される"
            )
            .Shape("crossing-diagonals-4", LayoutKind.Grid, columns: 2)
            .Metric("交差 0", diagram => ExpectCrossings(diagram, 0));

        yield return Row(
                "grid-places-all-without-overlap-custom-7",
                "LayoutGrid(リレーション考慮): 全エンティティが重複なく配置される"
            )
            .Custom(
                "7 表（0-6, 1-5, 2-4, 0-3）",
                LayoutKind.Grid,
                () => BuildEdges(7, [(0, 6), (1, 5), (2, 4), (0, 3)]),
                columns: 3
            );

        yield return Row(
                "grid-is-deterministic-custom-6",
                "LayoutGrid(リレーション考慮): 結果が決定的である"
            )
            .Custom(
                "6 表（0-5, 1-4, 2-3）",
                LayoutKind.Grid,
                () => BuildEdges(6, [(0, 5), (1, 4), (2, 3)]),
                columns: 2
            );

        yield return Row(
                "grid-reduces-crossings-vs-legacy-custom-12",
                "LayoutGrid(リレーション考慮): 従来配置より交差が減る"
            )
            .Custom("12 表（i→(i+5)%12 のリング）", LayoutKind.Grid, BuildStep5Ring, columns: 4)
            .Metric(
                "関係なしの LayoutGrid（4 列）より交差が少ない",
                diagram => FewerCrossingsThanLegacyGrid(diagram, 4)
            );

        // 階層
        yield return Row(
                "tree-reorders-levels-removes-crossings-custom-7",
                "LayoutTree: 階層内の並べ替えでリレーション線の交差が解消される"
            )
            .Custom(
                "7 表（R→A,B,C,D・A→X,Y・B→X）",
                LayoutKind.Tree,
                () => BuildEdges(7, [(0, 1), (0, 2), (0, 3), (0, 4), (1, 5), (1, 6), (2, 5)])
            )
            .Metric("交差 0", diagram => ExpectCrossings(diagram, 0));

        yield return Row(
                "tree-keeps-order-with-fewest-crossings-custom-9",
                "LayoutTree: 並べ替えの途中で交差が最も少なかった並びを採る"
            )
            .Custom(
                "9 表（最後の往復の並びでは交差が残る図）",
                LayoutKind.Tree,
                () =>
                    BuildEdges(
                        9,
                        [
                            (0, 2),
                            (0, 3),
                            (0, 4),
                            (0, 5),
                            (0, 7),
                            (1, 2),
                            (1, 6),
                            (1, 8),
                            (3, 8),
                            (4, 5),
                            (5, 6),
                        ]
                    )
            )
            .Metric("交差 0", diagram => ExpectCrossings(diagram, 0));

        yield return Row(
                "tree-routes-long-lines-around-tables-skip-level-4",
                "LayoutTree: 段を飛び越す線が、間の段の表の上を通らない"
            )
            .Shape("skip-level-4", LayoutKind.Tree)
            .Metric("表の上を通る線 0", ExpectNoLinesOverTables);

        yield return Row(
                "tree-wraps-wide-level-masters-24",
                "LayoutTree: 表の多い段を折り返し、横に伸ばしすぎない"
            )
            .Shape("masters-24", LayoutKind.Tree)
            .Metric(
                "幅が、23 表を 1 段に並べた幅（7,260）の半分未満",
                diagram =>
                {
                    var width =
                        diagram.Entities.Max(e => e.X + e.Width) - diagram.Entities.Min(e => e.X);

                    return width < 7260 / 2 ? null : $"幅 {width:N0}";
                }
            );

        yield return Row(
                "tree-keeps-eight-tables-in-one-level-custom-9",
                "LayoutTree: 8 表までの段は、小さい図でも折り返さない"
            )
            .Custom(
                "9 表（R→8 表）",
                LayoutKind.Tree,
                () => BuildEdges(9, [.. Enumerable.Range(1, 8).Select(i => (0, i))])
            )
            .Metric(
                "子の 8 表が同じ段",
                diagram =>
                {
                    var levels = diagram.Entities.Skip(1).Select(e => e.Y).Distinct().Count();

                    return levels == 1 ? null : $"子の段 {levels}";
                }
            );

        yield return Row(
                "tree-keeps-long-line-lanes-narrow-custom-41",
                "LayoutTree: 段を飛び越す線が多くても、通り道で横に広がりすぎない"
            )
            .Custom(
                "41 表（R→40 表）",
                LayoutKind.Tree,
                () => BuildEdges(41, [.. Enumerable.Range(1, 40).Select(i => (0, i))])
            )
            .Metric(
                "幅が 7,000 未満",
                diagram =>
                {
                    var width =
                        diagram.Entities.Max(e => e.X + e.Width) - diagram.Entities.Min(e => e.X);

                    return width < 7000 ? null : $"幅 {width:N0}";
                }
            );

        yield return Row(
                "tree-gives-up-lanes-over-limit-custom-700",
                "LayoutTree: 通り道が上限を超える図では通り道を取らず、時間を掛けすぎない"
            )
            .Custom(
                "700 表の鎖と、両端から内側へ順に組む飛び越しの線 250 本（通り道は 112,250 で、上限の 100,000 を超える）",
                LayoutKind.Tree,
                () =>
                    BuildEdges(
                        700,
                        [
                            .. Enumerable.Range(0, 699).Select(i => (i, i + 1)),
                            .. Enumerable.Range(0, 250).Select(i => (i, 699 - i)),
                        ]
                    )
            )
            .Metric(
                "どの表も同じ X（通り道が無いので 1 列になる）",
                diagram =>
                {
                    var columns = diagram.Entities.Select(e => Math.Round(e.X)).Distinct().Count();

                    return columns == 1 ? null : $"X の種類 {columns}";
                }
            );

        yield return Row(
                "tree-puts-late-master-right-above-its-child-late-master-5",
                "LayoutTree: 下の段からだけ参照される親は、その子のすぐ上の段に来る"
            )
            .Shape("late-master-5", LayoutKind.Tree)
            .Metric(
                "E4 が、同じ子を持つ E2 と同じ段",
                diagram =>
                    diagram.Entities[4].Y == diagram.Entities[2].Y
                        ? null
                        : $"E4 の Y {diagram.Entities[4].Y}・E2 の Y {diagram.Entities[2].Y}"
            );

        yield return Row(
                "tree-turns-one-line-of-ring-ring-8",
                "LayoutTree: 1 つの循環では 1 本だけを逆向きにする"
            )
            .Shape("ring-8", LayoutKind.Tree)
            .Metric("上向きの線 1", diagram => ExpectUpwardLines(diagram, 1));

        yield return Row(
                "tree-turns-one-line-of-cycle-cycle-3-with-entry",
                "LayoutTree: 外から参照される循環でも、逆向きは循環の中の 1 本だけ"
            )
            .Shape("cycle-3-with-entry", LayoutKind.Tree)
            .Metric("上向きの線 1", diagram => ExpectUpwardLines(diagram, 1));

        yield return Row(
                "tree-counts-same-pair-lines-once-custom-4",
                "LayoutTree: 同じ 2 表の間の線は、何本あっても 1 本と同じ配置になる"
            )
            .Custom(
                "4 表（E0→E1→E2→E3・E0→E3 が 3 本）",
                LayoutKind.Tree,
                () => BuildEdges(4, [(0, 1), (1, 2), (2, 3), (0, 3), (0, 3), (0, 3)])
            )
            .Metric(
                "E0→E3 が 1 本の図と座標が同じ",
                diagram =>
                {
                    var single = BuildEdges(4, [(0, 1), (1, 2), (2, 3), (0, 3)]);
                    LayoutRunner.Apply(LayoutKind.Tree, single);
                    var bad = diagram
                        .Entities.Zip(single.Entities)
                        .Where(pair =>
                            pair.First.X != pair.Second.X || pair.First.Y != pair.Second.Y
                        )
                        .Select(pair => pair.First.TableName)
                        .ToList();

                    return bad.Count == 0 ? null : $"座標が違う: {string.Join(", ", bad)}";
                }
            );

        yield return Row(
                "tree-puts-isolated-last-star-with-isolated-8",
                "LayoutTree: つながりの無い表は、つながりのある表の右か下に来る"
            )
            .Shape("star-with-isolated-8", LayoutKind.Tree)
            .Metric(
                "孤立の表（E5〜E7）が、つながりのある表の外接矩形の右端より右か下端より下",
                diagram =>
                {
                    var connected = diagram.Entities.Take(5).ToList();
                    var right = connected.Max(e => e.X + e.Width);
                    var bottom = connected.Max(e => e.Y + e.DisplayHeight);
                    var bad = diagram
                        .Entities.Skip(5)
                        .Where(e => e.X < right && e.Y < bottom)
                        .Select(e => $"{e.TableName} ({e.X}, {e.Y})")
                        .ToList();

                    return bad.Count == 0 ? null : $"右でも下でもない: {string.Join(", ", bad)}";
                }
            );

        yield return Row(
                "tree-aligns-chain-under-its-parent-custom-6",
                "LayoutTree: 横の位置をつながる相手へ寄せる"
            )
            .Custom(
                "6 表（R→A,B,C・C→D→E）",
                LayoutKind.Tree,
                () => BuildEdges(6, [(0, 1), (0, 2), (0, 3), (3, 4), (4, 5)])
            )
            .Metric(
                "C→D と D→E の線の、軸からのずれの比が 0.1 未満",
                diagram =>
                {
                    var bad = diagram
                        .Relationships.Skip(3)
                        .Where(line => LayoutMetrics.AxisDeviation(line) >= 0.1)
                        .Select(line =>
                            $"{LayoutMetrics.Name(line)}={LayoutMetrics.AxisDeviation(line):F3}"
                        )
                        .ToList();

                    return bad.Count == 0 ? null : $"傾いた線: {string.Join(", ", bad)}";
                }
            );

        yield return Row(
                "tree-packs-components-custom-40",
                "LayoutTree: つながりごとに組んで詰め、離れたつながりを横に並べ続けない"
            )
            .Custom(
                "40 表（独立した 20 組）",
                LayoutKind.Tree,
                () => BuildEdges(40, [.. Enumerable.Range(0, 20).Select(i => (i * 2, i * 2 + 1))])
            )
            .Metric(
                "どの線も縦にまっすぐ",
                diagram =>
                {
                    var bad = diagram
                        .Relationships.Where(line => LayoutMetrics.AxisDeviation(line) > 1e-9)
                        .Select(LayoutMetrics.Name)
                        .ToList();

                    return bad.Count == 0 ? null : $"傾いた線: {string.Join(", ", bad)}";
                }
            )
            .Metric(
                "幅が、20 組を横 1 列に並べた幅（6,300）の半分未満",
                diagram =>
                {
                    var width =
                        diagram.Entities.Max(e => e.X + e.Width) - diagram.Entities.Min(e => e.X);

                    return width < 6300 / 2 ? null : $"幅 {width:N0}";
                }
            );

        // 力学モデル
        yield return Row(
                "force-aligns-independent-pairs-independent-pairs-4",
                "LayoutForceDirected: 独立ペアのリレーション線が軸へ整列する"
            )
            .Shape("independent-pairs-4", LayoutKind.Force)
            .Metric(
                "すべての線の軸からのずれの比が 0.1 未満",
                diagram =>
                {
                    var bad = diagram
                        .Relationships.Where(rel => LayoutMetrics.AxisDeviation(rel) >= 0.1)
                        .Select(rel =>
                            $"{rel.Source.TableName}-{rel.Target.TableName}={LayoutMetrics.AxisDeviation(rel):F3}"
                        )
                        .ToList();

                    return bad.Count == 0 ? null : $"軸からずれた線: {string.Join(", ", bad)}";
                }
            );

        yield return Row(
                "force-aligns-majority-of-ring-edges-ring-8",
                "LayoutForceDirected: リング構成でも線の過半数が軸へ整列する"
            )
            .Shape("ring-8", LayoutKind.Force)
            .Metric(
                "軸からのずれの比が 0.25 未満の線が過半数",
                diagram =>
                {
                    var aligned = diagram.Relationships.Count(rel =>
                        LayoutMetrics.AxisDeviation(rel) < 0.25
                    );

                    return aligned > diagram.Relationships.Count / 2
                        ? null
                        : $"整列した線 {aligned} / {diagram.Relationships.Count}";
                }
            );

        yield return Row(
                "force-reduces-crossings-vs-grid-custom-12",
                "LayoutForceDirected: 従来格子配置より交差が減る"
            )
            .Custom("12 表（i→(i+5)%12 のリング）", LayoutKind.Force, BuildStep5Ring)
            .Metric(
                "関係なしの LayoutGrid（4 列）より交差が少ない",
                diagram => FewerCrossingsThanLegacyGrid(diagram, 4)
            );

        yield return Row(
                "force-produces-compact-layout-ring-8",
                "LayoutForceDirected: 配置がコンパクトに収まる"
            )
            .Shape("ring-8", LayoutKind.Force)
            .Metric(
                "外接矩形の面積が 400,000 未満",
                diagram =>
                {
                    var area = LayoutMetrics.BoundingArea(diagram.Entities);

                    return area < 400_000 ? null : $"面積 {area:N0}";
                }
            );

        yield return Row(
                "force-packs-isolated-entities-star-with-isolated-8",
                "LayoutForceDirected: 孤立エンティティもコンパクトに配置される"
            )
            .Shape("star-with-isolated-8", LayoutKind.Force)
            .Metric(
                "孤立の表（E5〜E7）の最寄りの表までの中心間距離が 360 未満",
                diagram =>
                {
                    var bad = diagram
                        .Entities.Skip(5)
                        .Select(entity =>
                            (
                                entity.TableName,
                                Distance: LayoutMetrics.NearestCenterDistance(
                                    entity,
                                    diagram.Entities
                                )
                            )
                        )
                        .Where(item => item.Distance >= 360)
                        .Select(item => $"{item.TableName}={item.Distance:F1}")
                        .ToList();

                    return bad.Count == 0
                        ? null
                        : $"取り残された孤立の表: {string.Join(", ", bad)}";
                }
            );

        yield return Row(
                "force-normalizes-to-margin-ring-8",
                "LayoutForceDirected: 座標が Margin 以上へ正規化される"
            )
            .Shape("ring-8", LayoutKind.Force)
            .Metric(
                "全表の X・Y が Margin（40）以上",
                diagram =>
                {
                    var bad = diagram
                        .Entities.Where(e => e.X < Margin - 1e-6 || e.Y < Margin - 1e-6)
                        .Select(e => $"{e.TableName} ({e.X}, {e.Y})")
                        .ToList();

                    return bad.Count == 0 ? null : $"Margin 未満: {string.Join(", ", bad)}";
                }
            );
    }

    /// <summary>表の数とリレーション（表の番号の組）から、元のテストと同じ初期座標（負）の図を作る</summary>
    private static LayoutDiagram BuildEdges(int count, (int From, int To)[] edges)
    {
        var entities = Enumerable
            .Range(0, count)
            .Select(i => LayoutShapes.NewEntity($"E{i}"))
            .ToList();
        var relationships = edges
            .Select(edge => LayoutShapes.NewRelationship(entities[edge.From], entities[edge.To]))
            .ToList();

        return new LayoutDiagram(entities, relationships, 0);
    }

    /// <summary>12 表の i→(i+5)%12 のリング</summary>
    private static LayoutDiagram BuildStep5Ring() =>
        BuildEdges(12, [.. Enumerable.Range(0, 12).Select(i => (i, (i + 5) % 12))]);

    /// <summary>交差の数が期待と等しいか</summary>
    private static string? ExpectCrossings(LayoutDiagram diagram, int expected)
    {
        var crossings = LayoutMetrics.Crossings(diagram.Relationships);

        return crossings == expected ? null : $"交差 {crossings}（期待 {expected}）";
    }

    /// <summary>両端でない表の上を通る線が無いか</summary>
    private static string? ExpectNoLinesOverTables(LayoutDiagram diagram)
    {
        var bad = LayoutMetrics.LinesOverTables(diagram);

        return bad.Count == 0 ? null : string.Join(", ", bad);
    }

    /// <summary>子が親より上にある線の数が期待と等しいか</summary>
    private static string? ExpectUpwardLines(LayoutDiagram diagram, int expected)
    {
        var upward = diagram.Relationships.Where(LayoutMetrics.IsUpward).ToList();

        return upward.Count == expected
            ? null
            : $"上向きの線 {upward.Count}（期待 {expected}）: {string.Join(", ", upward.Select(LayoutMetrics.Name))}";
    }

    /// <summary>同じ図をリレーションなしの格子（従来配置）で並べたときより、交差が厳密に少ないか</summary>
    private static string? FewerCrossingsThanLegacyGrid(LayoutDiagram diagram, int columns)
    {
        var legacy = BuildStep5Ring();
        AutoLayoutService.LayoutGrid(legacy.Entities, columns);

        var actual = LayoutMetrics.Crossings(diagram.Relationships);
        var baseline = LayoutMetrics.Crossings(legacy.Relationships);

        return actual < baseline ? null : $"交差 {actual}（従来配置 {baseline} より少ないはず）";
    }
}
