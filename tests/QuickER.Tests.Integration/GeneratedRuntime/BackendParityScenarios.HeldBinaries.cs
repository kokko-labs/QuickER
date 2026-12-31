using System;
using System.Collections.Generic;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 除外 blob に値を持つ行の更新のシナリオ（計算列の blob と、対照の利用者が書く blob × 更新の入口）と、計算列の blob の口。リモートの
/// 2 つを含む 5 つの実装先で流れる
/// </summary>
/// <remarks>
/// <para>
/// 計算列の値は DB が作り、どの更新も書かない。<c>WithUnboundedBinary</c> で読んだ行は値を持つので、断ると、読んだ行のほかの列を変えて
/// 保存できない。ほかの列は書かれ、計算列は保存先の値のまま残る（式を評価しないインメモリは、普通の計算列と同じく、行の持つ値を残す）。
/// </para>
/// <para>
/// 利用者が書く列の値は、更新が書かないまま受けると黙って失われるので、断る。EF Core は除外列も全列で書く（docs に書いてある違い）。
/// </para>
/// </remarks>
public static partial class BackendParityScenarios
{
    private const string HeldKey = "folder_items/20";

    private static ParityOp[] HeldBinarySeeds =>
        [
            new SeedOp(new FolderRow(1, "root")),
            new SeedOp(new FolderItemRow(20, "first", Label: 1, Scan: [0xA1], ScanDigest: [0xD1])),
        ];

    private static IEnumerable<ParityScenario> HeldBinaryScenarios()
    {
        foreach (var entry in Enum.GetValues<ParityHeldBinaryEntry>())
        {
            yield return new(
                $"blob-computed-held-{entry}",
                HeldBinarySeeds,
                [
                    new UpdateHoldingBinaryOp(20, ParityHeldBinary.Computed, entry),
                    HeldOutcome(entry, "written=True", "written=True"),
                    HeldState(
                        entry,
                        ParityExpect.Either(
                            "computed-keeps-the-stored-value",
                            kind => kind == ParityBackendKind.InMemory,
                            ParityExpect.StateRow(
                                "in-memory",
                                HeldKey,
                                Caption(entry),
                                "scan=A1",
                                "digest=9998"
                            ),
                            ParityExpect.StateRow(
                                "database",
                                HeldKey,
                                Caption(entry),
                                "scan=A1",
                                "digest=D1"
                            )
                        )
                    ),
                ],
                CompareWithBaseline: false
            );
            yield return new(
                $"blob-written-held-{entry}",
                HeldBinarySeeds,
                [
                    new UpdateHoldingBinaryOp(20, ParityHeldBinary.Written, entry),
                    HeldOutcome(entry, "throws InvalidOperationException", "status=400"),
                    HeldState(
                        entry,
                        ParityExpect.Either(
                            "written-is-not-lost",
                            kind => kind == ParityBackendKind.EfCore,
                            ParityExpect.StateRow("written", HeldKey, Caption(entry), "scan=9998"),
                            ParityExpect.StateRow(
                                "refused",
                                HeldKey,
                                "caption='first'",
                                "scan=A1",
                                "digest=D1"
                            )
                        )
                    ),
                ],
                CompareWithBaseline: false
            );
        }

        // EF Core 単独のサーバーは、どの除外 blob の口も持たない（404）
        foreach (var verb in new[] { "READ", "HOOK", "PUT", "DELETE" })
        {
            yield return new(
                $"blob-computed-endpoint-{verb}",
                HeldBinarySeeds,
                [
                    new ComputedBinaryEndpointOp(20, verb),
                    verb switch
                    {
                        "READ" => ParityExpect.OutcomeByKind(
                            "computed-is-read",
                            "found=True bytes=D1",
                            efCore: "throws NotSupportedException",
                            remoteEfCoreOnly: "throws RemoteRepositoryException status=404"
                        ),
                        "HOOK" => ParityExpect.OutcomeByKind(
                            "computed-is-not-written-by-hook",
                            "write=throws ArgumentException param=propertyName",
                            efCore: "write=throws NotSupportedException",
                            remoteEfCoreOnly: "write=throws NotSupportedException"
                        ),
                        _ => ParityExpect.OutcomeByKind(
                            "computed-has-no-write",
                            UpdateHoldingBinaryOp.NoWire,
                            remote: "status=405",
                            remoteEfCoreOnly: "status=404"
                        ),
                    },
                    ParityExpect.StateRow("computed-endpoint-stored", HeldKey, "digest=D1"),
                ],
                CompareWithBaseline: false
            );
        }

        static string Caption(ParityHeldBinaryEntry entry) =>
            entry == ParityHeldBinaryEntry.SaveEditedByAfter
                ? $"caption='{ParityHookCaptionEdits.Caption}'"
                : "caption='edited'";

        // EF Core（直結）はどちらの列でも書ける。要求を直に送る入口は、通信の無い実装先では何もしない
        static ExpectOp HeldOutcome(ParityHeldBinaryEntry entry, string direct, string wire) =>
            UpdateHoldingBinaryOp.IsWire(entry)
                ? ParityExpect.Either(
                    "held-wire-outcome",
                    ParityBackendKinds.IsRemote,
                    ParityExpect.Outcome("sent", wire),
                    ParityExpect.Outcome("no-wire", UpdateHoldingBinaryOp.NoWire)
                )
                : ParityExpect.OutcomeByKind("held-outcome", direct, efCore: "written=True");

        static ExpectOp HeldState(ParityHeldBinaryEntry entry, ExpectOp expected) =>
            UpdateHoldingBinaryOp.IsWire(entry)
                ? ParityExpect.Either(
                    "held-wire-stored",
                    ParityBackendKinds.IsRemote,
                    expected,
                    ParityExpect.StateRow("untouched", HeldKey, "caption='first'")
                )
                : expected;
    }
}
