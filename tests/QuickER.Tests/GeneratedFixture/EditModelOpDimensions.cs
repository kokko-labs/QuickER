using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel の操作の列のエンジンの次元表・網羅しない組・台帳の行</summary>
/// <remarks>
/// <para>
/// 因子は群・段 1 の 1 手目と 2 手目・段 2・段 3。（群, 1 手目, 2 手目）を 3 因子の組まで網羅する（群ごとの順序つきの手の組）。
/// 段 4 の戻しは受け入れの後の形で決まるので因子に入れない（生成器が判定役に聞いて足す）。
/// </para>
/// <para>
/// <c>isValid</c> には型として呼べない組だけを書く。呼べるが作らない組は、作らない形の宣言
/// （<see cref="EditModelOpSequenceNotGenerated"/>）の Id ごとの規則（<see cref="ExclusionOf"/>）で外し、網羅しない組の一覧
/// （<see cref="GapsFor"/>）はその規則から作る（どの完成した割り当ても規則で外れる組だけを載せる）。
/// </para>
/// </remarks>
internal static class EditModelOpDimensions
{
    /// <summary>群の因子</summary>
    public const string GroupFactor = "Group";

    /// <summary>段 1 の 1 手目の因子</summary>
    public const string Move1Factor = "Move1";

    /// <summary>段 1 の 2 手目の因子</summary>
    public const string Move2Factor = "Move2";

    /// <summary>段 2 の因子</summary>
    public const string Stage2Factor = "Stage2";

    /// <summary>段 3 の因子</summary>
    public const string AcceptFactor = "Accept";

    /// <summary>段 4 の因子（台帳の照らす先の表 <see cref="BuildLedgerTable"/> だけが持つ）</summary>
    public const string Stage4Factor = "Stage4";

    /// <summary>エンジンの部分の名前</summary>
    public const string Part = "EditModelOps";

    /// <summary>コレクションの群の 1 手目のうち、対象をコレクションから外す手（置き換えに要るインデクサの位置が無くなる）</summary>
    private static readonly HashSet<string> TakesTargetOff = new(StringComparer.Ordinal)
    {
        "RM",
        "RP",
        "CL",
        "BR",
    };

    /// <summary>段 2 の行を変える手の水準（保存用の組み立ての後に置く位置 A・B だけ。位置 F の手は組み立て直しの前に置く）</summary>
    private static readonly HashSet<string> MutatingStage2 = EditModelOpSequence
        .Stage2Options.Where(option =>
            option.Point is EmPoint.BeforeSave or EmPoint.BeforeAccept
            && EditModelOpVocabulary.Mutates(option.Move)
        )
        .Select(option => EditModelOpVocabulary.Stage2LevelOf(option.Point, option.Move))
        .ToHashSet(StringComparer.Ordinal);

    /// <summary>段 2 の水準の名前 → 位置と手</summary>
    private static readonly Dictionary<string, (EmPoint Point, EmMove Move)> Stage2ByLevel =
        EditModelOpSequence.Stage2Options.ToDictionary(
            option => EditModelOpVocabulary.Stage2LevelOf(option.Point, option.Move),
            StringComparer.Ordinal
        );

    /// <summary>型として呼べる割り当ての因子（段 3 は呼べるかに関わらない）</summary>
    private static readonly string[] CallableFactors =
    [
        GroupFactor,
        Move1Factor,
        Move2Factor,
        Stage2Factor,
    ];

    /// <summary>型として呼べる完成した割り当て（群・段 1・段 2）の、因子の部分集合ごとの射影（部分の割り当ての判定に使う）</summary>
    private static readonly Lazy<HashSet<string>> CallableProjections = new(
        BuildCallableProjections
    );

    /// <summary>群（次元表の水準の順）</summary>
    public static IReadOnlyList<EmGroup> Groups => EditModelOpGroups.All;

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } = BuildTable();

    /// <summary>台帳の照らす先の表（次元表に段 4 の因子を足したもの）</summary>
    /// <remarks>
    /// <para>
    /// 段 4（受け入れの後の戻しとその後の手）は判定役が受け入れの後の形から決めるので、網羅の計数の次元表 <see cref="Table"/> には入れない。
    /// 分岐の軸の台帳の水準（戻しを跨ぐ）が段 4 の手を生成の表の水準として照らせるように、QuickER.Tests の照らす先の出どころだけがこの表を読む。
    /// </para>
    /// <para>段 4 の水準は、戻し全部と、子孫への手を持つ群が戻した対象の子へ当てる手（MarkAdded・Remove）の組。</para>
    /// </remarks>
    public static DimensionTable BuildLedgerTable()
    {
        var restores = Enum.GetValues<EmRestore>();
        var levels = restores
            .Select(restore => EditModelOpVocabulary.Stage4LevelOf(restore, EmMove.None))
            .Concat(
                new[] { EmMove.MarkChildAdded, EmMove.RemoveChild }.Select(move =>
                    EditModelOpVocabulary.Stage4LevelOf(EmRestore.Target, move)
                )
            )
            .Select(name => new Level(name))
            .ToList();

        return new DimensionTable(
            Table.EngineId,
            [
                .. Table.Factors,
                new Factor(
                    Stage4Factor,
                    levels,
                    "段 4（受け入れの後の戻しとその後の手。台帳の照らす先だけが読む）"
                ),
            ],
            Table.Strength3Groups,
            IsCallable
        );
    }

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.GeneratedRuntime,
            Part,
            "EditModel の操作の列（段 1〜4 の手の全積・インメモリ・判定役は画面の意図のモデル）",
            Table,
            ScenarioCount: 0,
            [
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpSequenceTests.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpSequenceNotGenerated.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpKnownFailures.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpDimensions.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpSequence.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpOracle.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpRunner.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpGroups.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpWorlds.QueryFixture.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpWorlds.ConcurrencyFixture.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelOpWorlds.InMemoryFixture.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban",
                "src/QuickER.Runtime",
            ]
        );

    /// <summary>作らない形の規則：割り当て（全因子）が呼べるが作らない組なら、作らない形の宣言の Id を返す（作るなら null）</summary>
    /// <param name="assignment">割り当て（全因子）</param>
    public static string? ExclusionOf(IReadOnlyDictionary<string, string> assignment)
    {
        var group = Groups.Single(group => group.Id == assignment[GroupFactor]);
        var move1 = assignment[Move1Factor];
        var move2 = assignment[Move2Factor];

        if (
            group.TargetKind == EmTargetKind.Element
            && (move1 == "RS" || (move2 == "RS" && !TakesTargetOff.Contains(move1)))
        )
        {
            return "restore-while-in-collection";
        }

        // 段 2 の戻しも、段 1 の後に対象がコレクションの外にあるときだけ作る
        if (
            group.TargetKind == EmTargetKind.Element
            && Stage2ByLevel[assignment[Stage2Factor]].Move == EmMove.Restore
            && !TargetOffAfter(move1, move2)
        )
        {
            return "restore-while-in-collection";
        }

        var (point, stage2Move) = Stage2ByLevel[assignment[Stage2Factor]];

        // 保存に入る組み立ての前の手（段 1 の 2 手と位置 F の手）
        string[] beforeSave =
        [
            move1,
            move2,
            point == EmPoint.AfterFailedSave ? EditModelOpVocabulary.LevelOf(stage2Move) : "none",
        ];

        if (group.HasParentMove && beforeSave.Contains("CL") && beforeSave.Contains("PR"))
        {
            return "deleted-parent-with-released-children";
        }

        if (
            assignment[AcceptFactor] == nameof(EmAccept.AcceptChanges)
            && MutatingStage2.Contains(assignment[Stage2Factor])
        )
        {
            return "accept-changes-after-later-change";
        }

        if (
            group.TargetKind == EmTargetKind.Root
            && assignment[AcceptFactor] == nameof(EmAccept.AcceptChanges)
            && RootMarkedAtSave(beforeSave[0], beforeSave[1], beforeSave[2])
        )
        {
            return "accept-changes-on-deleted-root";
        }

        return null;
    }

    /// <summary>根の削除の印が保存の組み立てで立っているか（段 1 の 2 手と位置 F の手を当てた後）</summary>
    private static bool RootMarkedAtSave(string move1, string move2, string failedSaveMove)
    {
        var marked = false;
        var open = false;
        var snapshot = false;

        foreach (var move in new[] { move1, move2, failedSaveMove })
        {
            switch (move)
            {
                case "MR":
                    marked = true;
                    break;
                case "BM":
                    if (!open)
                    {
                        open = true;
                        snapshot = marked;
                    }

                    marked = true;
                    break;
                case "BE" or "CE":
                    if (open)
                    {
                        marked = snapshot;
                        open = false;
                    }

                    break;
            }
        }

        return marked;
    }

    /// <summary>
    /// 群の網羅しない組の一覧（群を固定した網羅すべき組のうち、型として呼べてどれかの完成した割り当てが作られる組を除いたもの。
    /// 項目の指摘の番号は外した規則の作らない形の Id）
    /// </summary>
    /// <param name="group">群</param>
    public static IReadOnlyList<CoverageGapEntry> GapsFor(EmGroup group)
    {
        var fixedLevels = FixedLevels(group);
        var required = Table
            .RequiredPairs(fixedLevels)
            .Concat(Table.RequiredTriples(fixedLevels))
            .Distinct()
            .ToList();
        var covered = new HashSet<string>(StringComparer.Ordinal);
        var excludedBy = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        foreach (var assignment in FullAssignments(group))
        {
            var exclusion = ExclusionOf(assignment);

            foreach (var tuple in required.Where(tuple => tuple.IsContainedIn(assignment)))
            {
                if (exclusion is null)
                {
                    covered.Add(tuple.Key);
                }
                else
                {
                    if (!excludedBy.TryGetValue(tuple.Key, out var ids))
                    {
                        ids = new HashSet<string>(StringComparer.Ordinal);
                        excludedBy[tuple.Key] = ids;
                    }

                    ids.Add(exclusion);
                }
            }
        }

        var shapes = EditModelOpSequenceNotGenerated.Declaration.Shapes.ToDictionary(
            shape => shape.Id,
            StringComparer.Ordinal
        );
        var gaps = new List<CoverageGapEntry>();

        foreach (var tuple in required.Where(tuple => !covered.Contains(tuple.Key)))
        {
            var ids = excludedBy[tuple.Key].Order(StringComparer.Ordinal).ToList();
            var finding = string.Join("+", ids);
            var reason =
                "作らない形の宣言 EditModelOpSequenceNotGenerated の "
                + string.Join("・", ids.Select(id => $"{id}（{shapes[id].Shape}）"));
            var items = tuple.Items.ToArray();
            var pending = ids.Select(id => shapes[id])
                .FirstOrDefault(shape => shape.Kind == KnownKind.Pending);

            gaps.Add(
                pending is null
                    ? CoverageGap.AcceptedTuple(group.Id, finding, reason, items)
                    : CoverageGap.Tuple(group.Id, finding, pending.FixedIn!, reason, items)
            );
        }

        return gaps;
    }

    /// <summary>群を固定する水準</summary>
    /// <param name="group">群</param>
    public static IReadOnlyDictionary<string, string> FixedLevels(EmGroup group) =>
        new Dictionary<string, string>(StringComparer.Ordinal) { [GroupFactor] = group.Id };

    /// <summary>群の、型として呼べる全部の割り当て（全因子）</summary>
    private static IEnumerable<IReadOnlyDictionary<string, string>> FullAssignments(EmGroup group)
    {
        var moves = Table.Factor(Move1Factor).Levels.Select(level => level.Name).ToList();
        var stage2 = Table.Factor(Stage2Factor).Levels.Select(level => level.Name).ToList();
        var accepts = Table.Factor(AcceptFactor).Levels.Select(level => level.Name).ToList();

        foreach (var move1 in moves)
        {
            foreach (var move2 in moves)
            {
                foreach (var point in stage2)
                {
                    foreach (var accept in accepts)
                    {
                        var assignment = new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            [GroupFactor] = group.Id,
                            [Move1Factor] = move1,
                            [Move2Factor] = move2,
                            [Stage2Factor] = point,
                            [AcceptFactor] = accept,
                        };

                        if (Table.IsValid(assignment))
                        {
                            yield return assignment;
                        }
                    }
                }
            }
        }
    }

    /// <summary>次元表を作る</summary>
    private static DimensionTable BuildTable()
    {
        var moveLevels = new[]
        {
            EmMove.None,
            EmMove.Edit,
            EmMove.MarkRemoved,
            EmMove.Remove,
            EmMove.Replace,
            EmMove.Restore,
            EmMove.Clear,
            EmMove.BeginEditCancel,
            EmMove.BeginRemoveCancel,
            EmMove.RemoveParent,
            EmMove.Detach,
            EmMove.BeginDetachCancel,
            EmMove.BeginMark,
            EmMove.MarkChildRemoved,
            EmMove.MarkChildAndGrandchildRemoved,
        }
            .Select(move => new Level(EditModelOpVocabulary.LevelOf(move)))
            .ToList();
        var stage2Levels = EditModelOpSequence
            .Stage2Options.Select(option => new Level(
                EditModelOpVocabulary.Stage2LevelOf(option.Point, option.Move)
            ))
            .ToList();

        return new DimensionTable(
            EngineIds.GeneratedRuntime,
            [
                new Factor(
                    GroupFactor,
                    Groups.Select(group => new Level(group.Id)).ToList(),
                    "世界 × 対象 × 行の出どころ"
                ),
                new Factor(Move1Factor, moveLevels, "段 1（組み立ての前）の 1 手目"),
                new Factor(Move2Factor, moveLevels, "段 1 の 2 手目"),
                new Factor(
                    Stage2Factor,
                    stage2Levels,
                    "段 2（A＝組み立てと保存の間・F＝保存が投げた後と組み立て直しの間・B＝保存と受け入れの間）の手"
                ),
                new Factor(
                    AcceptFactor,
                    Enum.GetValues<EmAccept>()
                        .Select(accept => new Level(accept.ToString()))
                        .ToList(),
                    "段 3（保存のフックと受け入れ）"
                ),
            ],
            [new FactorGroup(GroupFactor, Move1Factor, Move2Factor)],
            IsCallable
        );
    }

    /// <summary>型として呼べる割り当てか（原理的に起こり得ない組だけを偽にする。部分の割り当ては、呼べる完成した割り当てに含まれるか）</summary>
    private static bool IsCallable(IReadOnlyDictionary<string, string> assignment) =>
        CallableProjections.Value.Contains(
            ProjectionKey(
                CallableFactors
                    .Select(factor => assignment.TryGetValue(factor, out var level) ? level : null)
                    .ToArray()
            )
        );

    /// <summary>完成した割り当て（群・段 1 の 2 手・段 2）が型として呼べるか</summary>
    private static bool IsCallableFull(EmGroup group, string move1, string move2, string stage2)
    {
        // 表現：手が 1 つの列は 2 手目を none にする（1 手目が none で 2 手目がある割り当ては列を表さない）
        if (move1 == "none" && move2 != "none")
        {
            return false;
        }

        // 群の対象の形に無い手は呼べない（インデクサ・Clear・Remove はコレクションだけ、null の代入は単一の子だけ、親を外すのは孫だけ、
        // 子孫の削除の印は子孫への手を持つ群だけ）
        if (!HasMove(group, move1) || !HasMove(group, move2))
        {
            return false;
        }

        // 置き換え（インデクサ）は対象がコレクションにあるときだけ呼べる（位置が要る）
        if (
            group.TargetKind == EmTargetKind.Element
            && move2 == "RP"
            && TakesTargetOff.Contains(move1)
        )
        {
            return false;
        }

        var (_, stage2Move) = Stage2ByLevel[stage2];

        // 根は外すコレクションも付け直すナビゲーションも持たない（外す手・戻す手が無い）
        if (group.TargetKind == EmTargetKind.Root && stage2Move is EmMove.Remove or EmMove.Restore)
        {
            return false;
        }

        // 昇格させない列の編集は、その列を持つ型の対象だけ（手書きの partial が ShouldMarkUpdated を偽にする列）
        if (stage2Move == EmMove.EditUnpromoted && !group.HasUnpromotedColumn)
        {
            return false;
        }

        // 位置 F の Clear はコレクションの群だけ（段 1 の Clear と同じ）
        if (stage2Move == EmMove.Clear && group.TargetKind != EmTargetKind.Element)
        {
            return false;
        }

        // 段 2 の取り消しの水準は、段 1 が開いたまま残した行の編集を取り消す手（開いた行の編集が無ければ取り消す手が無い）
        return stage2Move != EmMove.CancelEdit || EditOpenAfter(group, move1, move2);
    }

    /// <summary>段 1 の 2 手の後に対象がコレクションの外にあるか（コレクションの要素の群）</summary>
    private static bool TargetOffAfter(string move1, string move2) =>
        TakesTargetOff.Contains(move2) || (TakesTargetOff.Contains(move1) && move2 != "RS");

    /// <summary>段 1 の 2 手の後に対象の行の編集が開いているか</summary>
    /// <remarks>
    /// 開くのは BeginMark だけ。閉じるのは、行の編集を取り消す手（BeginEdit…CancelEdit の手は開いた編集を取り消して閉じる）と、
    /// コレクションにある要素を外す手（Remove・置き換え・Clear は外す要素の行の編集を手放す）。単一の子の null の代入と親を外す手は、
    /// 対象の行の編集に触らない。
    /// </remarks>
    private static bool EditOpenAfter(EmGroup group, string move1, string move2)
    {
        var open = false;
        var inCollection = group.TargetKind == EmTargetKind.Element;

        foreach (var move in new[] { move1, move2 })
        {
            switch (move)
            {
                case "BM":
                    open = true;
                    break;
                case "BE":
                case "BN":
                    open = false;
                    break;
                case "BR":
                    open = false;
                    inCollection = false;
                    break;
                case "RM" or "RP" or "CL" when group.TargetKind == EmTargetKind.Element:
                    if (inCollection)
                    {
                        open = false;
                        inCollection = false;
                    }

                    break;
                case "RS" when group.TargetKind == EmTargetKind.Element:
                    inCollection = true;
                    break;
            }
        }

        return open;
    }

    /// <summary>呼べる完成した割り当ての射影を作る</summary>
    private static HashSet<string> BuildCallableProjections()
    {
        var moves = Table.Factor(Move1Factor).Levels.Select(level => level.Name).ToList();
        var projections = new HashSet<string>(StringComparer.Ordinal);

        foreach (var group in Groups)
        {
            foreach (var move1 in moves)
            {
                foreach (var move2 in moves)
                {
                    foreach (var stage2 in Stage2ByLevel.Keys)
                    {
                        if (!IsCallableFull(group, move1, move2, stage2))
                        {
                            continue;
                        }

                        string[] levels = [group.Id, move1, move2, stage2];

                        for (var mask = 0; mask < 1 << levels.Length; mask++)
                        {
                            projections.Add(
                                ProjectionKey(
                                    levels
                                        .Select((level, i) => (mask & (1 << i)) != 0 ? level : null)
                                        .ToArray()
                                )
                            );
                        }
                    }
                }
            }
        }

        return projections;
    }

    /// <summary>射影の鍵（割り当てに無い因子は *）</summary>
    private static string ProjectionKey(string?[] levels) =>
        string.Join("|", levels.Select(level => level ?? "*"));

    /// <summary>群の段 1 の語彙に手があるか（none は真）</summary>
    private static bool HasMove(EmGroup group, string level) =>
        level == "none"
        || group.Stage1Vocabulary.Any(move => EditModelOpVocabulary.LevelOf(move) == level);
}
