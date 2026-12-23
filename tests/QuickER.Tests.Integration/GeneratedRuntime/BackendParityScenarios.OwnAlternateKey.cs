using System;
using System.Collections.Generic;
using System.Linq;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 自分の代替キーを参照する外部キーを持つ行の、代替キーを変える更新のシナリオ（表 <c>anchors</c>）。リモート面で組むので 5 つの
/// 実装先で流れる
/// </summary>
/// <remarks>
/// <para>
/// 軸は、外部キーの列の形（<see cref="OwnKeyColumn"/>＝NULL 許容・別の外部キーとの共有・一意・代替キーでもある列）× 保存先で指して
/// いた行（自分・ほかの行）× 書いた後に指す行（<see cref="OwnKeyTarget"/>）× 経路（<see cref="OwnKeyWrite"/>）。QuickER 版は 1 つの
/// UPDATE で書くので、書いた後の値だけが外部キーに合えばよい。EF Core 版は代替キーを SaveChanges の前に自分で書くので、その UPDATE の
/// 時点の外部キーの値も要る。
/// </para>
/// <para>
/// 代替キーでもある列（<c>pair_code</c>）は、どの行も一意な値で自分を指すので、自分からの 3 つの行き先だけを流す。ほかの行の値は
/// 一意制約が断る（インメモリも一意制約は検査する）。EF Core 版は SaveChanges でこの列を書かないので、途中の値を書くと、断る代わりに
/// 別の値が残る。
/// </para>
/// </remarks>
public static partial class BackendParityScenarios
{
    /// <summary>書いた後に外部キーが指す行</summary>
    private enum OwnKeyTarget
    {
        /// <summary>自分の新しい代替キー（共有する列では、<c>anchor_codes</c> に無い値）</summary>
        Self,

        /// <summary>自分の新しい代替キーで、<c>anchor_codes</c> にもある値（共有する列だけ）</summary>
        SelfInBoth,

        /// <summary>ほかの行</summary>
        Other,

        /// <summary>NULL（NULL 許容の列だけ）</summary>
        Null,

        /// <summary>同じ保存で先に入れる新しい行</summary>
        NewRow,

        /// <summary>自分の古い代替キー（無くなる値）</summary>
        OldSelf,
    }

    private static IEnumerable<ParityScenario> OwnAlternateKeyScenarios()
    {
        foreach (var column in Enum.GetValues<OwnKeyColumn>())
        {
            var shared = column is OwnKeyColumn.Link or OwnKeyColumn.Base or OwnKeyColumn.Solo;
            var notNull = column is OwnKeyColumn.Home or OwnKeyColumn.Base or OwnKeyColumn.Pair;

            foreach (var target in Enum.GetValues<OwnKeyTarget>())
            {
                if (
                    (target == OwnKeyTarget.SelfInBoth && !shared)
                    || (target == OwnKeyTarget.Null && notNull)
                    || (target == OwnKeyTarget.NewRow && column == OwnKeyColumn.Pair)
                )
                {
                    continue;
                }

                foreach (var write in Enum.GetValues<OwnKeyWrite>())
                {
                    if ((target == OwnKeyTarget.NewRow) != (write == OwnKeyWrite.SaveAfterNewRow))
                    {
                        continue;
                    }

                    foreach (
                        var fromSelf in column == OwnKeyColumn.Pair
                            ? new[] { true }
                            : new[] { true, false }
                    )
                    {
                        // 自分を指していなかった行の、古い自分のキーは、書く前から無い値を指す形と変わらない
                        if (fromSelf || target != OwnKeyTarget.OldSelf)
                        {
                            yield return OwnKeyScenario(column, target, write, fromSelf, shared);
                        }
                    }
                }
            }
        }
    }

    private static ParityScenario OwnKeyScenario(
        OwnKeyColumn column,
        OwnKeyTarget target,
        OwnKeyWrite write,
        bool fromSelf,
        bool shared
    )
    {
        var name =
            $"own-key-{column}-from-{(fromSelf ? "self" : "other")}-to-{target switch
            {
                OwnKeyTarget.Self => "self",
                OwnKeyTarget.SelfInBoth => "self-in-both",
                OwnKeyTarget.Other => "other",
                OwnKeyTarget.Null => "null",
                OwnKeyTarget.NewRow => "new-row",
                _ => "old-self",
            }}-{write switch
            {
                OwnKeyWrite.Update => "update-async",
                OwnKeyWrite.Save => "save",
                _ => "save-many",
            }}".ToLowerInvariant();
        var before = fromSelf ? "C2" : "C1";
        var after = target switch
        {
            OwnKeyTarget.Self or OwnKeyTarget.SelfInBoth => "C9",
            OwnKeyTarget.Other => "C3",
            OwnKeyTarget.NewRow => "C8",
            OwnKeyTarget.OldSelf => "C2",
            _ => null,
        };
        ParityOp[] seeds =
        [
            .. new[] { "C1", "C2", "C3", "C8" }
                .Concat(target == OwnKeyTarget.SelfInBoth ? ["C9"] : [])
                .Select(code => new SeedOp(new AnchorCodeRow(code))),
            new SeedOp(new AnchorRow(1)),
            new SeedOp(new AnchorRow(2, column, before)),
            new SeedOp(new AnchorRow(3)),
        ];
        var move = new MoveOwnKeyOp(write, column, after);
        var result = write switch
        {
            OwnKeyWrite.Update => "updated=True",
            OwnKeyWrite.Save => "rows=1",
            _ => "rows=2",
        };
        var fragment =
            $"{column.ToString().ToLowerInvariant()}={(after is null ? "null" : $"'{after}'")}";
        var written = ParityExpect.StateRow(
            $"{name}-written",
            "anchors/2",
            "code='C9'",
            "label='moved'",
            fragment
        );
        var kept = ParityExpect.StateRow(
            $"{name}-not-written",
            "anchors/2",
            "code='C2'",
            "label='seed'",
            $"{column.ToString().ToLowerInvariant()}='{before}'"
        );

        // 代替キーでもある列へほかの行の値を書く形は、どの実装先も一意制約が断る
        if (column == OwnKeyColumn.Pair && target == OwnKeyTarget.Other)
        {
            return new(
                name,
                seeds,
                [move, ParityExpect.Throws($"{name}-refused", "store-rejected"), kept]
            );
        }

        // 書いた後の値が外部キーに合わない形は、どの DB の実装先も断る（インメモリは外部キーを検査しない＝受け入れた差で打ち切る）
        if (target == OwnKeyTarget.OldSelf || (shared && target == OwnKeyTarget.Self))
        {
            return new(
                name,
                seeds,
                [
                    new DeviatingOp(move, ParityDeviation.ReferencedKeyUpdate),
                    ParityExpect.Throws($"{name}-refused", "store-rejected"),
                    kept,
                ]
            );
        }

        // 別の外部キーと共有する列が NULL を持てないか一意なら、EF Core 版が先に書ける値は保存する値だけで、同じ保存で入れる行は
        // その時点でまだ無い。EF Core 版だけが断り、別の値は残らない
        if (
            fromSelf
            && target == OwnKeyTarget.NewRow
            && column is (OwnKeyColumn.Base or OwnKeyColumn.Solo)
        )
        {
            return new(
                name,
                seeds,
                [
                    move,
                    ParityExpect.OutcomeByKind(
                        $"{name}-only-ef-core-refuses",
                        result,
                        efCore: ParityStep.StoreRejected,
                        remoteEfCoreOnly: ParityStep.StoreRejected
                    ),
                    ParityExpect.ForKind(ParityBackendKind.EfCore, kept),
                    ParityExpect.ForKind(ParityBackendKind.RemoteEfCoreOnly, kept),
                    ParityExpect.ForKind(ParityBackendKind.Ado, written),
                    ParityExpect.ForKind(ParityBackendKind.InMemory, written),
                    ParityExpect.ForKind(ParityBackendKind.Remote, written),
                ],
                CompareWithBaseline: false
            );
        }

        return new(name, seeds, [move, ParityExpect.Outcome($"{name}-saved", result), written]);
    }
}
