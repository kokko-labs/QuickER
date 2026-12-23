using System.Collections.Generic;
using System.Linq;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 自己参照の表の一覧を木に組んだグラフの保存のシナリオ。リモート面で組むので 5 つの実装先で流れる
/// </summary>
/// <remarks>
/// <para>
/// 自分か自分の下の行を親に持つ行は、木に組むと自分の下に自分と同じ実体を持つ（輪）。軸は、輪の形（自分だけ・2 行・3 行・単一の子・
/// 根の下・輪でない共有）× 変えた行（なし・根・ほかの子・根の削除）× 保存の引数 × 保存の口。
/// </para>
/// <para>
/// 期待は 3 つ。輪の行も、その下の行も変わっていなければ、輪は保存に影響しない。保存が輪をたどって変わった行へ 2 通りの道で着くなら、
/// 2 つの一覧に入った同じ実体と同じく断る。カスケードしない保存は輪をたどらない。
/// </para>
/// <para>
/// リモートの 2 つの実装先では、クライアントが数えた行とサーバーが本文から数えた行の数が合わなければ、保存の応答の突き合わせが
/// 断って赤になる。要求の本文は、通信の照合（<c>OpenApiWireCheck</c>）が説明書と照らす（一覧の要素の <c>null</c> は赤）。
/// </para>
/// </remarks>
public static partial class BackendParityScenarios
{
    // All の初期化から読むので、フィールドでなくプロパティにする（部分クラスのファイルをまたぐ初期化の順は決まらない）
    private static ParitySaveOptions RootOnly => new(CascadeSave: false);
    private static ParitySaveOptions RootOnlyDelete => new(CascadeDelete: false);

    /// <summary>根（社員 1）が輪に入る形：名前・種・輪にする手・木に組んだときの行ごとの子（状態は <c>*</c>）</summary>
    private static (string Name, ParityOp[] Seeds, ParityOp[] Links, string Tree)[] RootRings =>
        [
            ("self", [new SeedOp(new EmployeeRow(1, "a", Manager: 1))], [], "1:*[1//]"),
            (
                "two",
                [
                    new SeedOp(new EmployeeRow(1, "a")),
                    new SeedOp(new EmployeeRow(2, "b", Manager: 1)),
                ],
                [new LinkEmployeeOp(1, Manager: 2, Successor: null)],
                "1:*[2//] 2:Unchanged[1//]"
            ),
            (
                "three",
                [
                    new SeedOp(new EmployeeRow(1, "a")),
                    new SeedOp(new EmployeeRow(2, "b", Manager: 1)),
                    new SeedOp(new EmployeeRow(3, "c", Manager: 2)),
                ],
                [new LinkEmployeeOp(1, Manager: 3, Successor: null)],
                "1:*[2//] 2:Unchanged[3//] 3:Unchanged[1//]"
            ),
            ("single", [new SeedOp(new EmployeeRow(1, "a", Successor: 1))], [], "1:*[//1]"),
        ];

    /// <summary>根の下に、自分を指導役に持つ社員 2（輪）と、ただの部下の社員 3</summary>
    private static ParityOp[] RingBelowRoot =>
        [
            new SeedOp(new EmployeeRow(1, "a")),
            new SeedOp(new EmployeeRow(2, "b", Manager: 1, Mentor: 2)),
            new SeedOp(new EmployeeRow(3, "c", Manager: 1)),
        ];

    /// <summary>社員 1 から順に、すぐ前の社員を上司に持つ社員の列。最後の社員だけ指導役を持つ</summary>
    private static IEnumerable<ParityOp> DeepChain(int count, int mentorOfLast) =>
        Enumerable
            .Range(1, count)
            .Select(id =>
                (ParityOp)
                    new SeedOp(
                        new EmployeeRow(
                            id,
                            $"e{id}",
                            Manager: id == 1 ? null : id - 1,
                            Mentor: id == count ? mentorOfLast : null
                        )
                    )
            );

    private static IEnumerable<ParityScenario> RingScenarios()
    {
        foreach (var (ring, seeds, links, tree) in RootRings)
        {
            foreach (var save in System.Enum.GetValues<TreeSave>())
            {
                var name = $"ring-{ring}-{save}".ToLowerInvariant();

                yield return Ring(
                    $"{name}-unchanged",
                    seeds,
                    links,
                    new SaveEmployeeTreeOp(Save: save),
                    $"saved=0 {tree.Replace("*", "Unchanged")}"
                );
                yield return Ring(
                    $"{name}-root-only",
                    seeds,
                    links,
                    new SaveEmployeeTreeOp(Updated: 1, Save: save, Options: RootOnly),
                    $"saved=1 {tree.Replace("*", "Unchanged")}"
                );
                yield return RefusedRing(
                    $"{name}-changed-root",
                    seeds,
                    links,
                    new SaveEmployeeTreeOp(Updated: 1, Save: save)
                );
                yield return RefusedRing(
                    $"{name}-removed-root",
                    seeds,
                    links,
                    new SaveEmployeeTreeOp(Removed: 1, Save: save)
                );
            }

            yield return Ring(
                $"ring-{ring}-mark-added",
                seeds,
                links,
                new MarkEmployeeTreeAddedOp(),
                tree.Replace("*", "Added").Replace("Unchanged", "Added")
            );
        }

        // 下の行を消さない削除。自分だけを指す行はほかの行に参照されないので、どの実装先でも消せる
        foreach (var (ring, seeds, links, tree) in RootRings)
        {
            if (seeds.Length > 1)
            {
                continue;
            }

            foreach (var cascadeSave in new[] { true, false })
            {
                yield return Ring(
                    $"ring-{ring}-removed-root-only-cascade-{(cascadeSave ? "save" : "none")}",
                    seeds,
                    links,
                    new SaveEmployeeTreeOp(
                        Removed: 1,
                        Options: RootOnlyDelete with
                        {
                            CascadeSave = cascadeSave,
                        }
                    ),
                    $"saved=1 {tree.Replace("*", "Removed")}"
                );
            }
        }

        // 輪の行の子に変わった行がある形は、その行へ 2 通りの道で着く。輪と変わった行のどちらが先でも同じ答えになる
        foreach (var descending in new[] { false, true })
        {
            yield return RefusedRing(
                $"ring-self-changed-child-{(descending ? "before" : "after")}-ring",
                [
                    new SeedOp(new EmployeeRow(1, "a", Manager: 1)),
                    new SeedOp(new EmployeeRow(2, "b", Manager: 1)),
                ],
                [],
                new SaveEmployeeTreeOp(Updated: 2, Descending: descending)
            );
        }

        foreach (var save in new[] { TreeSave.Root, TreeSave.ListOfRoot })
        {
            var name = $"ring-below-root-{save}".ToLowerInvariant();

            foreach (var updated in new[] { 1, 3 })
            {
                yield return Ring(
                    $"{name}-changed-{updated}",
                    RingBelowRoot,
                    [],
                    new SaveEmployeeTreeOp(Updated: updated, Save: save),
                    "saved=1 1:Unchanged[2,3//] 2:Unchanged[/2/] 3:Unchanged[//]"
                );
            }

            yield return Ring(
                $"{name}-removed-sibling",
                RingBelowRoot,
                [],
                new SaveEmployeeTreeOp(Removed: 3, Save: save),
                "saved=1 1:Unchanged[2//] 2:Unchanged[/2/] 3:Removed[//]"
            );
            yield return RefusedRing(
                $"{name}-removed-root",
                RingBelowRoot,
                [],
                new SaveEmployeeTreeOp(Removed: 1, Save: save)
            );
        }

        // 輪ではない、2 つの一覧に入った変わっていない同じ実体。先祖でないので 2 か所とも数え、本文にも 2 回書く
        foreach (var options in new[] { new ParitySaveOptions(), RootOnly })
        {
            yield return Ring(
                $"ring-none-shared-row-{(options.CascadeSave ? "cascade" : "root-only")}",
                [
                    new SeedOp(new EmployeeRow(1, "a")),
                    new SeedOp(new EmployeeRow(2, "b", Manager: 1)),
                    new SeedOp(new EmployeeRow(3, "c", Manager: 1)),
                    new SeedOp(new EmployeeRow(4, "d", Manager: 2, Mentor: 3)),
                ],
                [],
                new SaveEmployeeTreeOp(Updated: 1, Options: options),
                "saved=1 1:Unchanged[2,3//] 2:Unchanged[4//] 3:Unchanged[/4/] 4:Unchanged[//]"
            );
        }

        // 先祖が 16 行を超えると、先祖の引き方が 1 つずつの比較から集合へ変わる。集合を作った後の行（20）と、作る前からの行（2）が輪になる形
        yield return Ring(
            "ring-deep-changed-root",
            [.. DeepChain(20, mentorOfLast: 20)],
            [new LinkEmployeeOp(2, Manager: 1, Successor: 19)],
            new SaveEmployeeTreeOp(Updated: 1),
            "saved=1 "
                + string.Join(
                    " ",
                    Enumerable
                        .Range(1, 18)
                        .Select(id => $"{id}:Unchanged[{id + 1}//]")
                        .Concat(["19:Unchanged[20//2]", "20:Unchanged[/20/]"])
                )
        );

        // 深い所で 2 つの一覧に入った実体は、1 つめの道を抜けた後は先祖でない。変わっていれば浅い所と同じく断る
        yield return RefusedRing(
            "ring-none-deep-shared-row-changed",
            [
                .. DeepChain(20, mentorOfLast: 18),
                new SeedOp(new EmployeeRow(21, "leaf", Manager: 20)),
            ],
            [],
            new SaveEmployeeTreeOp(Updated: 20)
        );

        // 保存の順を変える計画（削除の後へ回す・手放した行を先に書く）も、動かす行の下の輪をたどる
        foreach (var takesDeleted in new[] { true, false })
        {
            yield return Ring(
                $"ring-below-tag-{(takesDeleted ? "taken-from-deleted" : "handed-over")}",
                [
                    new SeedOp(new AnchorCodeRow("C1")),
                    new SeedOp(new AnchorCodeRow("C2")),
                    new SeedOp(new AnchorRow(1)),
                ],
                [],
                new SaveTagAboveRingOp(takesDeleted),
                takesDeleted ? "saved=2 C1:C2" : "saved=2 C1:C9 C2:C1"
            );
        }

        // 代替キーでない一意な値を取る行も削除の後へ回す（EF Core 版が別の文脈で書くかは、下の行の代替キーまで見て決める）
        yield return Ring(
            "ring-below-successor-taken-from-deleted",
            [
                new SeedOp(new EmployeeRow(1, "a")),
                new SeedOp(new EmployeeRow(2, "b", Manager: 1, Mentor: 2)),
                new SeedOp(new EmployeeRow(4, "d")),
                new SeedOp(new EmployeeRow(3, "c", Successor: 4)),
            ],
            [],
            new SaveSuccessorAboveRingOp(),
            "saved=2 1:4 2: 4:"
        );
    }

    private static ParityScenario Ring(
        string name,
        ParityOp[] seeds,
        ParityOp[] links,
        ParityOp save,
        string expected
    ) => new(name, seeds, [.. links, save, ParityExpect.Outcome(name, expected)]);

    private static ParityScenario RefusedRing(
        string name,
        ParityOp[] seeds,
        ParityOp[] links,
        ParityOp save
    ) =>
        new(
            name,
            seeds,
            [
                .. links,
                save,
                ParityExpect.Throws(name, nameof(System.InvalidOperationException)),
                ParityExpect.StateRows($"{name}-rows", seeds.Length),
            ]
        );
}
