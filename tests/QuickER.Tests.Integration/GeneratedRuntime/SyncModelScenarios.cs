using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedSyncModelFixture;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// モデルの言葉で書いた決定的なシナリオ（初期データ・操作の列・必要なら最終値の期待）。
/// </summary>
/// <param name="Name">シナリオの名前（既知の失敗の一覧が名指しする）</param>
/// <param name="Setup">初期データ（サーバーの他者の書き込み。端末 2 台はこれへそろえてから始まる）</param>
/// <param name="Ops">操作の列</param>
/// <param name="Expect">
/// 静止化の後の最終値の期待（書き手が 2 人以上のキーのように、共通の表明では決められないもの）。
/// 違反は署名 <c>5/expect:{Name}</c> で報告する。
/// </param>
internal sealed record SyncModelScenario(
    string Name,
    IReadOnlyList<ModelWriteOp> Setup,
    IReadOnlyList<ModelOp> Ops,
    Func<ModelDbState, string?>? Expect = null
)
{
    /// <summary>
    /// 初期データの末尾の行（<see cref="SyncModelScenarios.Tail"/>）を足さない（空のサーバーから始める形。アンカーの順序を
    /// 確かめないシナリオだけが使う）
    /// </summary>
    public bool OmitsTail { get; init; }

    /// <summary>世界の端末（既定は端末 1・2。3 台目があって初めて起きる順序を書くシナリオだけが端末 3 を足す）</summary>
    public IReadOnlyList<ModelActor> Devices { get; init; } = SyncModelWorldShape.TwoDevices;

    /// <summary>すべての転送（既定）</summary>
    public static IReadOnlySet<SyncModelTransport> AllTransports { get; } =
        new HashSet<SyncModelTransport>(Enum.GetValues<SyncModelTransport>());

    /// <summary>
    /// シナリオを流す転送（直結・HTTP・実 SQL Server・HTTP × 実 SQL Server のテストがこの宣言から行を作る）。直結は必ず含む
    /// （ほかの転送のテストは直結の結果と比べる）。サーバー役の口（失敗の注入と割り込みの点）は、SQLite の代役も実 SQL Server も
    /// 同じ点で持つ（<see cref="SyncModelServerRepository{TEntity, TKey}"/>・<see cref="SyncModelFaultingRepository{TEntity, TKey}"/>）
    /// </summary>
    public IReadOnlySet<SyncModelTransport> Transports { get; init; } = AllTransports;

    /// <summary>
    /// 判定役の対照の行の端末の宣言（端末のエンジンを外から壊す包み。null なら製品の端末のまま）。宣言した壊し方が起きなければ
    /// <c>judge/break-not-fired:{壊し方}</c> の違反にする
    /// </summary>
    public SyncModelJudgeDevice? JudgeDevice { get; init; }

    /// <summary>
    /// 判定役の対照の行が期待する違反の署名の集合（表の名前を残した署名そのまま）。null なら宣言なし（既知の失敗の一覧で照らす）。
    /// 宣言のある行は既知の失敗の一覧を通さず、出た署名の集合とこの集合の一致で判定する（空集合は違反なしの表明）
    /// </summary>
    public IReadOnlySet<string>? ExpectedJudgeSignatures { get; init; }

    /// <summary>
    /// 小さい塊の端末（<see cref="SyncModelEngineDevice.OnSmallChunks"/>）で流すと、塊の経路の持ち越し（最後の段で書く行）が
    /// 1 行以上起きる形か。小さい塊の端末の Fact（<see cref="SyncSupportAdoSqliteEngineRuntimeTests.SmallChunkScenarios_MatchDirect"/>）が、
    /// 印のある行で持ち越しが起きたことを照らす（起きなければ形が塊をまたいでいない）
    /// </summary>
    public bool CarriesAcrossChunks { get; init; }

    /// <summary>
    /// 新しい行の札（札の対象の表 <c>SyncModelScenarios</c>＝手で書いたシナリオ。減るだけの写しに無い行は台帳の項目の Id か種別つきの
    /// 理由を持つ。tests/QuickER.Tests/TestSupport/CLAUDE.md「分岐の軸の台帳と新しい行の札」）
    /// </summary>
    public RowTag? Tag { get; init; }

    /// <summary>この転送のテストで流すか</summary>
    public bool RunsOn(SyncModelTransport transport) =>
        Transports.Contains(SyncModelTransport.Direct)
            ? Transports.Contains(transport)
            : throw new InvalidOperationException($"{Name} must run on the direct transport.");

    /// <summary>シナリオを流し、見つかった違反を返す</summary>
    /// <param name="ct">キャンセルトークン</param>
    /// <param name="options">世界の組み方（既定は直結・SQLite のサーバー役。端末の数はシナリオが決める）</param>
    public async Task<(IReadOnlyList<ModelFailure> Failures, IReadOnlyList<string> Log)> RunAsync(
        CancellationToken ct,
        SyncModelWorldOptions? options = null
    )
    {
        var world = (options ?? SyncModelWorldOptions.Direct) with { Devices = Devices };
        HashSet<JudgeBreak>? fired = null;

        if (JudgeDevice is not null)
        {
            (world, fired) = JudgeDevice.Apply(world);
        }

        await using var run = await SyncModelRun.StartAsync(
            [.. Setup, .. (OmitsTail ? [] : SyncModelScenarios.Tail)],
            ct,
            world
        );

        foreach (var op in Ops)
        {
            await run.ExecuteAsync(op);
        }

        await run.FinishAsync(requireArmedFaultsFired: true);
        var failures = run.Failures.ToList();

        // 宣言した壊し方が起きなかった対照の行は、行の誤り（壊す前に照らしても何も確かめていない）
        foreach (var brk in JudgeDevice?.Breaks.Where(b => !fired!.Contains(b)) ?? [])
        {
            failures.Add(new($"judge/break-not-fired:{brk.Kind}", brk.Describe()));
        }

        if (
            Expect is not null
            && !failures.Any(f => f.Signature.StartsWith("1/", StringComparison.Ordinal))
        )
        {
            var problem = Expect(await run.World.ReadStateAsync(ModelActor.Server, ct));

            if (problem is not null)
            {
                failures.Add(new($"5/expect:{Name}", problem));
            }
        }

        return (failures, run.Log);
    }
}

/// <summary>既知の失敗の一覧が名指しするシナリオの名前</summary>
internal static class ModelSyncScenarioNames
{
    /// <summary>4m-D1（品目）＝割り込みの点 × 形の行の 1 つ（<c>BeforeServerWrite</c> × 作り直した行の再削除）</summary>
    public const string D1Items = "interrupt-BeforeServerWrite-delete-recreated";

    /// <summary>4m-D1（フォルダー）＝rs6-offline-delete-reinsert の作り直しに割り込みを組んだ形</summary>
    public const string D1Folders = "d1-folder-recreate-delete";
}

/// <summary>決定的なシナリオの一覧（指摘ごとに 1 本＋書き手が 2 人のキーのポリシーごとの期待）</summary>
internal static partial class SyncModelScenarios
{
    private const ModelActor D1 = ModelActor.Device1;
    private const ModelActor D2 = ModelActor.Device2;
    private const ModelActor D3 = ModelActor.Device3;
    private const ModelActor SV = ModelActor.Server;
    private const ModelWriteVia Direct = ModelWriteVia.Direct;

    /// <summary>
    /// どのシナリオの初期データにも最後に足す行（版ありの表ごとに 1 行）。ローカルのアンカー（版列の MAX）を初期データの末尾に置き、
    /// ローカルで消した行が「アンカーより下に潜った行」になる形を作る（無いと、ローカルの行を全部消したときにアンカーが空へ
    /// 戻って全件を取り直し、順序の不具合を偶然すり抜ける）。
    /// </summary>
    public static IReadOnlyList<ModelWriteOp> Tail { get; } =
    [
        Folder(SV, 999, name: "tail"),
        Item(SV, 999, folder: 999, code: "tail"),
        new AddEventOp(SV, Direct, new DateTime(2026, 12, 31, 23, 0, 0).AddTicks(1), 999, "tail"),
    ];

    /// <summary>すべてのシナリオ</summary>
    public static IReadOnlyList<SyncModelScenario> All { get; } = Build();

    /// <summary>
    /// 割り込みの全積から生成するシナリオの名前（端末の書き手・前段ありと前段なしの洗い替え・サーバーの書き手）。札の対象の表から外す
    /// （来歴の行と同じく、水準を足すと行が増える全積の生成の行）
    /// </summary>
    public static IReadOnlySet<string> GeneratedInterruptNames { get; } =
        new HashSet<string>(
            [
                .. InterruptCells.Select(cell => cell.Name),
                .. RefreshForceInterruptCells.Select(cell => cell.Name),
                .. RefreshCleanInterruptCells.Select(cell => cell.Name),
                .. ServerInterruptCells.Select(cell => cell.Name),
            ],
            StringComparer.Ordinal
        );

    /// <summary>手で書いたシナリオ（割り込みの全積の生成を除く。札の対象の表）</summary>
    public static IReadOnlyList<SyncModelScenario> HandWritten =>
        [.. All.Where(scenario => !GeneratedInterruptNames.Contains(scenario.Name))];

    /// <summary>名前で引く</summary>
    public static SyncModelScenario Get(string name) => All.Single(s => s.Name == name);

    private static ModelSyncOp Sync(
        ModelActor device,
        SyncMode mode = SyncMode.Versioned,
        SyncConflictPolicy policy = SyncConflictPolicy.Collect,
        IReadOnlyList<string>? excluded = null,
        int batch = 500,
        bool propagateDeletes = true,
        bool blobs = true
    ) =>
        new(
            device,
            ModelSyncKind.Sync,
            mode,
            policy,
            excluded ?? [],
            blobs,
            batch,
            propagateDeletes
        );

    private static AddFolderOp Folder(
        ModelActor actor,
        int id,
        int? parent = null,
        string? name = null
    ) => new(actor, Direct, id, parent, name ?? $"f{id}");

    private static AddItemOp Item(
        ModelActor actor,
        int id,
        int folder,
        string? label = null,
        string? code = null
    ) => new(actor, Direct, id, folder, label, code ?? $"c-{id}", $"t{id}", $"0A0B{id:X4}");

    private static List<SyncModelScenario> Build()
    {
        var list = new List<SyncModelScenario>
        {
            // #12: 同じ表の中の削除伝搬が、親（小さいキー）を子より先に消す
            new(
                "12-selfref-propagation",
                [Folder(SV, 10), Folder(SV, 11, parent: 10)],
                [new DeleteFolderOp(SV, Direct, 11), new DeleteFolderOp(SV, Direct, 10), Sync(D1)]
            ),
            // #12: 同じ表の 3 段の親子がサーバーで消えたとき、削除伝搬は 1 回のランで全部を消す（参照されている親は、
            // 子を消した後の繰り返しで消す。静止化の次のランで消えると収束の表明では見えないので、ランの直後に見る）
            new(
                "12-selfref-propagation-completes-in-one-run",
                [Folder(SV, 12), Folder(SV, 13, parent: 12), Folder(SV, 14, parent: 13)],
                [
                    new DeleteFolderOp(SV, Direct, 14),
                    new DeleteFolderOp(SV, Direct, 13),
                    new DeleteFolderOp(SV, Direct, 12),
                    Sync(D1),
                    new ExpectLocalOp(D1, ModelTables.Folders, "12", null),
                    new ExpectLocalOp(D1, ModelTables.Folders, "13", null),
                    new ExpectLocalOp(D1, ModelTables.Folders, "14", null),
                ]
            ),
            // #13: サーバーにもある未送信の行（付け替えた品目）の新しい親を、削除伝搬が消す
            new(
                "13-propagation-pending-row-parent",
                [Folder(SV, 20), Folder(SV, 21), Item(SV, 30, folder: 20)],
                [
                    new UpdateItemOp(D1, Direct, 30, 21, null, "c-30", "moved"),
                    new DeleteFolderOp(SV, Direct, 21),
                    Sync(D1),
                ]
            ),
            // #13: 同じ形で、未送信の行が版なしの表（後勝ちのラン）
            new(
                "13-propagation-pending-label-parent",
                [Folder(SV, 22), Folder(SV, 23), new AddLabelOp(SV, Direct, "L22", 22, "cap")],
                [
                    new UpdateLabelOp(D1, Direct, "L22", 23, "moved"),
                    new DeleteFolderOp(SV, Direct, 23),
                    Sync(D1, mode: SyncMode.LastWriteWins),
                ]
            ),
            // #13: 打ち切りで古いまま残った子（降りてこなかった付け替え）が参照する親を、削除伝搬が消す
            new(
                "13-propagation-truncated-child",
                [
                    Folder(SV, 24),
                    Item(SV, 25, folder: 24),
                    Item(SV, 26, folder: 24),
                    Item(SV, 27, folder: 24),
                    new AddEventOp(
                        SV,
                        Direct,
                        new DateTime(2026, 3, 1, 9, 0, 0).AddTicks(1),
                        25,
                        "e"
                    ),
                ],
                [
                    new UpdateItemOp(D1, Direct, 27, 24, null, "c-27", "d1"),
                    new UpdateItemOp(SV, Direct, 27, 24, null, "c-27", "sv"),
                    new UpdateEventOp(
                        SV,
                        Direct,
                        new DateTime(2026, 3, 1, 9, 0, 0).AddTicks(1),
                        26,
                        "moved"
                    ),
                    new DeleteItemOp(SV, Direct, 25),
                    Sync(D1),
                ]
            ),
            // #15: Versioned の範囲外（版なしの表）のローカルの子を見ずに、削除伝搬が親を消す
            new(
                "15-propagation-versionless-child",
                [Folder(SV, 40), new AddLabelOp(SV, Direct, "L40", 40, "cap")],
                [new DeleteLabelOp(SV, Direct, "L40"), new DeleteFolderOp(SV, Direct, 40), Sync(D1)]
            ),
            // #15: ExcludedEntityTypes で外した表のローカルの子を見ずに、削除伝搬が親を消す
            new(
                "15-propagation-excluded-child",
                [Folder(SV, 41), Item(SV, 42, folder: 41)],
                [
                    new DeleteItemOp(SV, Direct, 42),
                    new DeleteFolderOp(SV, Direct, 41),
                    Sync(D1, excluded: [ModelTables.Items]),
                ]
            ),
            // #17: ローカルで消した親を指す新しい子が、ServerWins の解決で親より先に適用される
            new(
                "17-serverwins-deleted-parent",
                [Folder(SV, 50)],
                [
                    new DeleteFolderOp(D1, Direct, 50),
                    Folder(SV, 51, parent: 50),
                    Sync(D1),
                    Sync(D1, policy: SyncConflictPolicy.ServerWins),
                    // ServerWins が捨てる削除の親は、読み直して先に戻し、子も同じランで降りる
                    new ExpectLocalOp(D1, ModelTables.Folders, "50", "parent=null name=f50"),
                    new ExpectLocalOp(D1, ModelTables.Folders, "51", "parent=50 name=f51"),
                ]
            ),
            // N6: 既存の行を、同じランで新しく作った同じ表の行の下へ付け替える（271 の最初の変更は 270 の挿入より前）。
            // 同じ表の中は行の最後の変更の順に送るので、270 の挿入が付け替えより先に届く。断られた書き込みは、進展がある限り
            // 次の巡で送り直す
            new(
                "n6-upload-reparent-to-new-row",
                [Folder(SV, 271)],
                [
                    new UpdateFolderOp(D1, Direct, 271, null, "renamed"),
                    Folder(D1, 270),
                    new UpdateFolderOp(D1, Direct, 271, 270, "moved"),
                    Sync(D1),
                    Sync(D2),
                    new ExpectLocalOp(D2, ModelTables.Folders, "271", "parent=270 name=moved"),
                ]
            ),
            // N6: 同じ形を後勝ち＋ServerWins で。偽の ParentMissingOnServer を決着させて付け替えを捨てない
            new(
                "n6-reparent-lastwritewins-serverwins",
                [Folder(SV, 273)],
                [
                    new UpdateFolderOp(D1, Direct, 273, null, "renamed273"),
                    Folder(D1, 272),
                    new UpdateFolderOp(D1, Direct, 273, 272, "moved273"),
                    Sync(D1, mode: SyncMode.LastWriteWins, policy: SyncConflictPolicy.ServerWins),
                    Sync(D2),
                    new ExpectLocalOp(D2, ModelTables.Folders, "273", "parent=272 name=moved273"),
                ]
            ),
            // N6: 同じ表の親子を両方ローカルで消す（親を先に改名した）。同じ表の中は行の最後の変更の順に送るので、子の
            // 削除が親の削除より先に届く。断られた削除は、進展がある限り次の巡で送り直す
            new(
                "n6-delete-parent-recorded-first",
                [Folder(SV, 274), Folder(SV, 275, parent: 274)],
                [
                    new UpdateFolderOp(D1, Direct, 274, null, "renamed274"),
                    new DeleteFolderOp(D1, Direct, 275),
                    new DeleteFolderOp(D1, Direct, 274),
                    Sync(D1, mode: SyncMode.LastWriteWins, policy: SyncConflictPolicy.ServerWins),
                    new ExpectLocalOp(SV, ModelTables.Folders, "274", null),
                    new ExpectLocalOp(SV, ModelTables.Folders, "275", null),
                ]
            ),
            // N6: 外部キーで断られた書き込みはサーバーに何も残さない（blob の書き込みへ進まず、端末の行は未送信のまま残る）。
            // 品目 277 の blob を書き換えてから、サーバーで消えたフォルダー 278 の下へ移す
            new(
                "n6-refused-write-leaves-nothing",
                [Folder(SV, 276), Folder(SV, 278), Item(SV, 277, folder: 276)],
                [
                    new WritePayloadOp(D1, 277, "0C0C0C0C"),
                    new UpdateItemOp(D1, Direct, 277, 278, null, "c-277", "moved"),
                    new DeleteFolderOp(SV, Direct, 278),
                    Sync(D1),
                    new ExpectPayloadOp(SV, 277, "0A0B0115"),
                    new ExpectLocalOp(
                        SV,
                        ModelTables.Items,
                        "277",
                        "folder=276 label=null code=c-277 title=t277"
                    ),
                    Expect.Pending(D1).Exact($"{ModelTables.Items} key=277 row=present"),
                ]
            ),
            // N7（種 7 の形）: LocalWins がサーバーで消えた行を作り直そうとしたが、その間にサーバーの別の行が同じ code を
            // 取っていた。例外にせず UniqueValueTakenOnServer で報告し、他者の値を奪わない（記録は残る）
            new(
                "n7-localwins-resurrect-value-taken",
                [Folder(SV, 330), Item(SV, 331, folder: 330, code: "x1")],
                [
                    new UpdateItemOp(D1, Direct, 331, 330, null, "x1", "d1"),
                    new DeleteItemOp(SV, Direct, 331),
                    Item(SV, 332, folder: 330, code: "x1"),
                    Sync(D1, policy: SyncConflictPolicy.LocalWins),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Items,
                        "331",
                        "folder=330 label=null code=x1 title=d1"
                    ),
                    new ExpectLocalOp(SV, ModelTables.Items, "331", null),
                ]
            ),
            // N7（種 45 の形）: 削除して同じ code で作り直したが、削除が ModifiedOnServer の競合で届かない。後へ回した
            // 挿入はそれでもぶつかるので UniqueValueTakenOnServer で報告する
            new(
                "n7-delete-modified-then-insert-same-value",
                [Folder(SV, 333), Item(SV, 334, folder: 333, code: "x2")],
                [
                    new DeleteItemOp(D1, Direct, 334),
                    Item(D1, 335, folder: 333, code: "x2"),
                    new UpdateItemOp(SV, Direct, 334, 333, null, "x2", "sv"),
                    Sync(D1),
                    new ExpectLocalOp(SV, ModelTables.Items, "335", null),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Items,
                        "335",
                        "folder=333 label=null code=x2 title=t335"
                    ),
                ]
            ),
            // N7（種 34 の形）: 削除して同じ code で作り直したが、削除が DeleteRefusedOnServer（サーバーで足されたイベントが
            // 参照する）で届かない。LocalWins でも他者の値は奪わず、後へ回した挿入を UniqueValueTakenOnServer で報告する
            new(
                "n7-delete-refused-then-insert-same-value",
                [Folder(SV, 336), Item(SV, 337, folder: 336, code: "x3")],
                [
                    new DeleteItemOp(D1, Direct, 337),
                    Item(D1, 338, folder: 336, code: "x3"),
                    new AddEventOp(
                        SV,
                        Direct,
                        new DateTime(2026, 5, 1, 9, 0, 0).AddTicks(1),
                        337,
                        "e"
                    ),
                    Sync(D1, policy: SyncConflictPolicy.LocalWins),
                    new ExpectLocalOp(SV, ModelTables.Items, "338", null),
                    new ExpectLocalOp(
                        SV,
                        ModelTables.Items,
                        "337",
                        "folder=336 label=null code=x3 title=t337"
                    ),
                ]
            ),
            // N1×N2（種 214 の形）: ServerWins で捨てる品目 411 を未送信のイベントが参照して残し、サーバーの同じ code の
            // 品目 413 がぶつかって品目の表で打ち切る。後ろの表（イベント）の ServerWins も同じランで適用しないと、イベントの
            // 記録が残って 411 を参照し続け、毎回打ち切る。イベントの ServerWins を適用し、後の削除伝搬が 411 を消す
            new(
                "n1-serverwins-truncation-does-not-strand-children",
                [
                    Folder(SV, 410),
                    Item(SV, 411, folder: 410, code: "k1"),
                    Item(SV, 412, folder: 410),
                    new AddEventOp(
                        SV,
                        Direct,
                        new DateTime(2026, 6, 3, 8, 0, 0).AddTicks(7),
                        412,
                        "e"
                    ),
                ],
                [
                    new UpdateItemOp(D1, Direct, 411, 410, null, "k1", "d1"),
                    new UpdateEventOp(
                        D1,
                        Direct,
                        new DateTime(2026, 6, 3, 8, 0, 0).AddTicks(7),
                        411,
                        "moved"
                    ),
                    new DeleteItemOp(SV, Direct, 411),
                    Item(SV, 413, folder: 410, code: "k1"),
                    Sync(D1, policy: SyncConflictPolicy.ServerWins),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Events,
                        "2026-06-03 08:00:00.0000007",
                        "item=412 memo=e"
                    ),
                    new ExpectLocalOp(D1, ModelTables.Items, "411", null),
                    Sync(D1),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Items,
                        "413",
                        "folder=410 label=null code=k1 title=t413"
                    ),
                ]
            ),
            // 新規（案 N8・種 1733 の形）: サーバーで品目 421 が code m1 を手放し、品目 422 がそれを取り、その後 421 がもう
            // 一度更新された。流れ（版の昇順）では 422 が 421 より先に来て、端末の古い 421（m1）とぶつかり、毎回打ち切る
            new(
                "n8-unique-value-moved-then-updated",
                [Folder(SV, 420), Item(SV, 421, folder: 420, code: "m1")],
                [
                    new UpdateItemOp(SV, Direct, 421, 420, null, "m2", "t421"),
                    Item(SV, 422, folder: 420, code: "m1"),
                    new UpdateItemOp(SV, Direct, 421, 420, null, "m2", "later"),
                    Sync(D1),
                    Sync(D1),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Items,
                        "422",
                        "folder=420 label=null code=m1 title=t422"
                    ),
                ]
            ),
            // N8: 引き当てた行に未送信の変更があれば、読み直して上書きせずに打ち切る
            new(
                "n8-holder-with-unsent-change-stops",
                [Folder(SV, 440), Item(SV, 441, folder: 440, code: "q1")],
                [
                    new UpdateItemOp(D1, Direct, 441, 440, null, "q1", "d1"),
                    new UpdateItemOp(SV, Direct, 441, 440, null, "q2", "t441"),
                    Item(SV, 442, folder: 440, code: "q1"),
                    new UpdateItemOp(SV, Direct, 441, 440, null, "q2", "later"),
                    Sync(D1),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Items,
                        "441",
                        "folder=440 label=null code=q1 title=d1"
                    ),
                    new ExpectLocalOp(D1, ModelTables.Items, "442", null),
                ]
            ),
            // N8: 引き当てた行の未送信の記録をそのランの ServerWins が捨てるなら、読み直してよい
            new(
                "n8-serverwins-holder-is-read-back",
                [Folder(SV, 443), Item(SV, 444, folder: 443, code: "q3")],
                [
                    new UpdateItemOp(D1, Direct, 444, 443, null, "q3", "d1"),
                    new UpdateItemOp(SV, Direct, 444, 443, null, "q4", "t444"),
                    Item(SV, 445, folder: 443, code: "q3"),
                    new UpdateItemOp(SV, Direct, 444, 443, null, "q4", "later"),
                    Sync(D1, policy: SyncConflictPolicy.ServerWins),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Items,
                        "444",
                        "folder=443 label=null code=q4 title=later"
                    ),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Items,
                        "445",
                        "folder=443 label=null code=q3 title=t445"
                    ),
                ]
            ),
            // N8: 連鎖。421→422 の付け替えに続き、423 が 422 の手放した値を取る（読み直した行が別の行とさらにぶつかる）
            new(
                "n8-chain",
                [
                    Folder(SV, 450),
                    Item(SV, 451, folder: 450, code: "c1"),
                    Item(SV, 452, folder: 450, code: "c2"),
                ],
                [
                    new UpdateItemOp(SV, Direct, 452, 450, null, "c3", "t452"),
                    new UpdateItemOp(SV, Direct, 451, 450, null, "c2", "t451"),
                    Item(SV, 453, folder: 450, code: "c1"),
                    new UpdateItemOp(SV, Direct, 452, 450, null, "c3", "later452"),
                    new UpdateItemOp(SV, Direct, 451, 450, null, "c2", "later451"),
                    Sync(D1),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Items,
                        "453",
                        "folder=450 label=null code=c1 title=t453"
                    ),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Items,
                        "451",
                        "folder=450 label=null code=c2 title=later451"
                    ),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Items,
                        "452",
                        "folder=450 label=null code=c3 title=later452"
                    ),
                ]
            ),
            // N9: サーバーでイベントを別の品目へ付け替え、元の品目を消して、同じ code で新しい品目を作る。端末の古い
            // イベントが元の品目を参照して残すので、新しい品目がぶつかって品目の表で打ち切る。打ち切りを後ろの表へ
            // 連動させないので、イベントの付け替えが降り、削除伝搬が元の品目を消して、次のランで新しい品目が入る
            // （連動させると古いイベントが直らず、毎回同じところで止まる）
            new(
                "n9-stale-child-keeps-holder",
                [
                    Folder(SV, 455),
                    Item(SV, 456, folder: 455, code: "h1"),
                    Item(SV, 457, folder: 455),
                    new AddEventOp(
                        SV,
                        Direct,
                        new DateTime(2026, 8, 1, 8, 0, 0).AddTicks(3),
                        456,
                        "e"
                    ),
                ],
                [
                    new UpdateEventOp(
                        SV,
                        Direct,
                        new DateTime(2026, 8, 1, 8, 0, 0).AddTicks(3),
                        457,
                        "moved"
                    ),
                    new DeleteItemOp(SV, Direct, 456),
                    Item(SV, 458, folder: 455, code: "h1"),
                    Sync(D1),
                    Sync(D1),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Items,
                        "458",
                        "folder=455 label=null code=h1 title=t458"
                    ),
                ]
            ),
            // N9: フォルダの表が未送信の編集（競合）で打ち切っても、品目の表は続けて降ろす。打ち切り点より後ろにいた
            // 新しいフォルダ 472 を参照する品目 473 は、フォルダをサーバーから先に読み直してから入る
            new(
                "truncated-parent-read-back-across-tables",
                [Folder(SV, 470), Folder(SV, 471)],
                [
                    new UpdateFolderOp(D1, Direct, 470, null, "d1-470"),
                    new UpdateFolderOp(SV, Direct, 470, null, "sv-470"),
                    Folder(SV, 472),
                    Item(SV, 473, folder: 472),
                    Sync(D1),
                    new ExpectLocalOp(D1, ModelTables.Folders, "470", "parent=null name=d1-470"),
                    new ExpectLocalOp(D1, ModelTables.Folders, "472", "parent=null name=f472"),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Items,
                        "473",
                        "folder=472 label=null code=c-473 title=t473"
                    ),
                ]
            ),
            // N9: 同じ形で、読み直す親が自己参照の連鎖（品目 477 → フォルダ 476 → 親フォルダ 475。どちらも打ち切ったフォルダ
            // の表の打ち切り点より後ろ）。親の親も先にそろえる
            new(
                "truncated-parent-read-back-selfref-chain",
                [Folder(SV, 474)],
                [
                    new UpdateFolderOp(D1, Direct, 474, null, "d1-474"),
                    new UpdateFolderOp(SV, Direct, 474, null, "sv-474"),
                    Folder(SV, 475),
                    Folder(SV, 476, parent: 475),
                    Item(SV, 477, folder: 476),
                    Sync(D1),
                    new ExpectLocalOp(D1, ModelTables.Folders, "475", "parent=null name=f475"),
                    new ExpectLocalOp(D1, ModelTables.Folders, "476", "parent=475 name=f476"),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Items,
                        "477",
                        "folder=476 label=null code=c-477 title=t477"
                    ),
                ]
            ),
            // N9: フォルダの表が打ち切っても品目の表は続けるが、そろえられない親（この端末で消し、サーバーに断られて未送信の
            // まま残る削除）を参照する品目 480 は入れず、品目の表がそこで止まる（外部キー違反にしない）
            new(
                "truncated-parent-held-stops-child-table",
                [Folder(SV, 478), Folder(SV, 479)],
                [
                    new UpdateFolderOp(D1, Direct, 478, null, "d1-478"),
                    new UpdateFolderOp(SV, Direct, 478, null, "sv-478"),
                    new DeleteFolderOp(D1, Direct, 479),
                    Item(SV, 480, folder: 479),
                    Sync(D1),
                    new ExpectLocalOp(D1, ModelTables.Folders, "479", null),
                    new ExpectLocalOp(D1, ModelTables.Items, "480", null),
                ]
            ),
            // #24: 一意な値の「削除→同じ値で挿入」で後ろへ回した行の子孫（同じ表の子 292・別の表の子 293）も一緒に
            // 後ろへ回す。先に送ると、まだサーバーに無い親を参照して断られる
            new(
                "24-deferred-upsert-carries-children",
                [Folder(SV, 290, name: "uniq")],
                [
                    new DeleteFolderOp(D1, Direct, 290),
                    Folder(D1, 291, name: "uniq"),
                    Folder(D1, 292, parent: 291),
                    Item(D1, 293, folder: 291),
                    Sync(D1),
                    Sync(D2),
                    new ExpectLocalOp(D2, ModelTables.Folders, "291", "parent=null name=uniq"),
                    new ExpectLocalOp(D2, ModelTables.Folders, "292", "parent=291 name=f292"),
                    new ExpectLocalOp(
                        D2,
                        ModelTables.Items,
                        "293",
                        "folder=291 label=null code=c-293 title=t293"
                    ),
                ]
            ),
            // 親の読み直し: Collect では、親の未送信の削除は捨てられないので、親を戻さずにその子で打ち切る
            new(
                "parent-readback-collect-keeps-delete",
                [Folder(SV, 52)],
                [
                    new DeleteFolderOp(D1, Direct, 52),
                    Folder(SV, 53, parent: 52),
                    Sync(D1),
                    new ExpectLocalOp(D1, ModelTables.Folders, "52", null),
                    new ExpectLocalOp(D1, ModelTables.Folders, "53", null),
                ]
            ),
            // 親の読み直し: 連鎖して読み直す途中の祖父母（265）がローカルで未送信の削除なら戻さず、孫（267）で打ち切る
            // （直接の親の削除は保留の判定が止めるが、祖父母は読み直しの側でしか見えない）
            new(
                "parent-readback-collect-keeps-grandparent-delete",
                [Folder(SV, 265)],
                [
                    new DeleteFolderOp(D1, Direct, 265),
                    Folder(SV, 266, parent: 265),
                    Folder(SV, 267, parent: 266),
                    new UpdateFolderOp(SV, Direct, 266, 265, "renamed266"),
                    Sync(D1),
                    new ExpectLocalOp(D1, ModelTables.Folders, "265", null),
                    new ExpectLocalOp(D1, ModelTables.Folders, "266", null),
                    new ExpectLocalOp(D1, ModelTables.Folders, "267", null),
                ]
            ),
            // 親の読み直し: 同じ表の 3 段で、子が親・祖父母より先に降りてきても、連鎖して読み直して 1 回で降りる
            new(
                "parent-readback-selfref-chain",
                [Folder(SV, 255)],
                [
                    Folder(SV, 256),
                    Folder(SV, 257, parent: 256),
                    Folder(SV, 258, parent: 257),
                    new UpdateFolderOp(SV, Direct, 257, 256, "renamed257"),
                    new UpdateFolderOp(SV, Direct, 256, null, "renamed256"),
                    Sync(D1),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Folders,
                        "256",
                        "parent=null name=renamed256"
                    ),
                    new ExpectLocalOp(D1, ModelTables.Folders, "257", "parent=256 name=renamed257"),
                    new ExpectLocalOp(D1, ModelTables.Folders, "258", "parent=257 name=f258"),
                ]
            ),
            // 親の読み直し: 洗い替えで、親が後ろのバッチにあっても先に読み直し、そのバッチでは挿入し直さない
            new(
                "parent-readback-refresh-across-batches",
                [Folder(SV, 259)],
                [
                    Folder(SV, 260),
                    Folder(SV, 261, parent: 260),
                    new UpdateFolderOp(SV, Direct, 260, null, "renamed260"),
                    new ModelRefreshOp(D1, SyncMode.LastWriteWins, true, BatchSize: 1),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Folders,
                        "260",
                        "parent=null name=renamed260"
                    ),
                    new ExpectLocalOp(D1, ModelTables.Folders, "261", "parent=260 name=f261"),
                ]
            ),
            // 降りた親の行の状態は、サーバーが知っている行であることとその版を基準の版に持つ。その親を端末で編集しても、
            // 偽の DuplicateOnServer にならずに版で守る更新として上がる（263 は D2 が作って改名した親・262 は D1 の未送信の
            // 行で、ダウンロードはその行で打ち切らない）
            new(
                "parent-readback-ack-guards-later-edit",
                [Folder(SV, 262)],
                [
                    new UpdateFolderOp(D1, Direct, 262, null, "d1"),
                    Folder(D2, 263),
                    Folder(D2, 264, parent: 263),
                    Sync(D2),
                    new UpdateFolderOp(SV, Direct, 262, null, "sv"),
                    new UpdateFolderOp(D2, Direct, 263, null, "d2"),
                    Sync(D2),
                    Sync(D1),
                    new ExpectLocalOp(D1, ModelTables.Folders, "263", "parent=null name=d2"),
                    new ExpectLocalOp(D1, ModelTables.Folders, "264", "parent=263 name=f264"),
                    new UpdateFolderOp(D1, Direct, 263, null, "d1-263"),
                    Sync(D1),
                    Sync(D2),
                    new ExpectLocalOp(D2, ModelTables.Folders, "263", "parent=null name=d1-263"),
                ]
            ),
            // #18: ServerWins が、ローカルで消した部分木を子から戻す
            new(
                "18-serverwins-restore-subtree",
                [Folder(SV, 60), Folder(SV, 61, parent: 60)],
                [
                    new DeleteFolderOp(D1, Direct, 61),
                    new DeleteFolderOp(D1, Direct, 60),
                    Sync(D1, policy: SyncConflictPolicy.ServerWins),
                ]
            ),
            // #20: 自己参照の表のダウンロードが版の昇順で子を親より先に適用する
            new(
                "20-download-selfref-order",
                [Folder(SV, 70)],
                [
                    Folder(SV, 71),
                    Folder(SV, 72, parent: 71),
                    new UpdateFolderOp(SV, Direct, 71, null, "renamed71"),
                    Sync(D1),
                ]
            ),
            // #20: 同じ形で、洗い替え（RefreshAsync）
            new(
                "20-refresh-selfref-order",
                [Folder(SV, 73)],
                [
                    Folder(SV, 74),
                    Folder(SV, 75, parent: 74),
                    new UpdateFolderOp(SV, Direct, 74, null, "renamed74"),
                    new ModelRefreshOp(D1, SyncMode.LastWriteWins, true),
                ]
            ),
            // 区切り 42（型 4 #2）: 範囲外の表（Versioned の洗い替えの版なしの表）の行が範囲内の親を参照していると、
            // 洗い替えは何も消す前に断る（断らないと、NO ACTION の外部キーで全消しが失敗して先に消した表が空のまま残る）
            new(
                "42-refresh-refused-by-rows-outside",
                [Folder(SV, 90)],
                [
                    new AddLabelOp(D1, Direct, "L90", 90, "cap"),
                    new ModelRefreshOp(D1, SyncMode.Versioned, true, ExpectScopeRefusal: true),
                    Sync(D1, mode: SyncMode.LastWriteWins),
                ]
            ),
            // #21: 版なしの表で保留した行を飛ばすだけで打ち切らず、後ろの表の行がそれを参照して止まる（競合も返らない）
            new(
                "21-versionless-held-row-referenced",
                [Folder(SV, 80), Folder(SV, 82)],
                [
                    new DeleteFolderOp(D1, Direct, 80),
                    new AddLabelOp(SV, Direct, "L80", 80, "cap"),
                    Item(SV, 81, folder: 82, label: "L80"),
                    Sync(D1, mode: SyncMode.LastWriteWins),
                ]
            ),
            // 3r #4（C2）: Versioned＋ServerWins の捨てる予定の id がランの範囲で絞られず、範囲外の表（版なし）の未送信の
            // 削除を親の削除として数えないまま、それを参照する行を適用して止まる
            new(
                "c2-serverwins-out-of-scope-delete",
                [Folder(SV, 83), new AddLabelOp(SV, Direct, "L83", 83, "cap")],
                [
                    new DeleteLabelOp(D1, Direct, "L83"),
                    Item(SV, 84, folder: 83, label: "L83"),
                    Sync(D1, policy: SyncConflictPolicy.ServerWins),
                ]
            ),
            // #24: 一意な列の「削除→同じ値で挿入」を、アップロードが挿入から送って止まる
            new(
                "24-unique-delete-then-insert",
                [Folder(SV, 90), Item(SV, 91, folder: 90, code: "u1")],
                [new DeleteItemOp(D1, Direct, 91), Item(D1, 92, folder: 90, code: "u1"), Sync(D1)]
            ),
            // 新規（案 N1）: サーバーで一意な列の「削除→同じ値で挿入」が起きると、ダウンロードが挿入を削除伝搬より先に
            // 適用してローカルの一意制約で止まる（#24 のダウンロード側）
            new(
                "n1-download-unique-delete-then-insert",
                [Folder(SV, 110), Item(SV, 111, folder: 110, code: "v1")],
                [
                    new DeleteItemOp(SV, Direct, 111),
                    Item(SV, 112, folder: 110, code: "v1"),
                    Sync(D1),
                    // ダウンロードの前の削除伝搬が 111 を先に消すので、112 は同じランで降りる
                    new ExpectLocalOp(D1, ModelTables.Items, "111", null),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Items,
                        "112",
                        "folder=110 label=null code=v1 title=t112"
                    ),
                ]
            ),
            // N1: 同じ形を削除伝搬なしで。112 は 111 とぶつかる行で打ち切って降りず（例外にしない）、111 は残る
            new(
                "n1-download-unique-without-propagation",
                [Folder(SV, 113), Item(SV, 114, folder: 113, code: "v2")],
                [
                    new DeleteItemOp(SV, Direct, 114),
                    Item(SV, 115, folder: 113, code: "v2"),
                    Sync(D1, propagateDeletes: false),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Items,
                        "114",
                        "folder=113 label=null code=v2 title=t114"
                    ),
                    new ExpectLocalOp(D1, ModelTables.Items, "115", null),
                ]
            ),
            // 新規（案 N2）: ServerWins の読み直しが、ローカルで消した行を戻すとき、同じ一意な値で作り直した未送信の行が
            // 残っていてローカルの一意制約で止まる（#24 の ServerWins 側）
            new(
                "n2-serverwins-unique-delete-then-insert",
                [Folder(SV, 140), Item(SV, 141, folder: 140, code: "w1")],
                [
                    new DeleteItemOp(D1, Direct, 141),
                    Item(D1, 142, folder: 140, code: "w1"),
                    Sync(D1, policy: SyncConflictPolicy.ServerWins),
                    // サーバーに無い 142 を先に消してから 141 を戻す（同じランで）
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Items,
                        "141",
                        "folder=140 label=null code=w1 title=t141"
                    ),
                    new ExpectLocalOp(D1, ModelTables.Items, "142", null),
                    new ExpectLocalRowChangeOp(
                        D1,
                        ModelTables.Items,
                        "142",
                        SyncLocalRowChangeReason.DiscardedByServerWins
                    ),
                    new ExpectLocalRowChangeOp(
                        D1,
                        ModelTables.Items,
                        "141",
                        SyncLocalRowChangeReason.DiscardedByServerWins
                    ),
                    new ExpectLocalRowChangeOp(
                        D1,
                        ModelTables.Items,
                        "142",
                        SyncLocalRowChangeReason.DiscardedByServerWins
                    ),
                ]
            ),
            // N2: 同じ形を削除伝搬なしで。142 は残り、141 は 142 とぶつかるので戻さず記録を残す（例外にしない）
            new(
                "n2-serverwins-unique-without-propagation",
                [Folder(SV, 143), Item(SV, 144, folder: 143, code: "w2")],
                [
                    new DeleteItemOp(D1, Direct, 144),
                    Item(D1, 145, folder: 143, code: "w2"),
                    Sync(D1, policy: SyncConflictPolicy.ServerWins, propagateDeletes: false),
                    new ExpectLocalOp(D1, ModelTables.Items, "144", null),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Items,
                        "145",
                        "folder=143 label=null code=w2 title=t145"
                    ),
                ]
            ),
            // 新規（案 N3）: 親の表を ExcludedEntityTypes で外した実行のダウンロードが、ローカルに無い親を参照する子を
            // 適用して止まる
            new(
                "n3-download-parent-table-excluded",
                [Folder(SV, 150)],
                [
                    Folder(SV, 151),
                    Item(SV, 152, folder: 151),
                    Sync(D1, excluded: [ModelTables.Folders]),
                ]
            ),
            // N3: 同じ形で、親が版なしの表（Versioned の実行の範囲外）
            new(
                "n3-download-parent-versionless",
                [Folder(SV, 153)],
                [
                    new AddLabelOp(SV, Direct, "L153", 153, "cap"),
                    Item(SV, 154, folder: 153, label: "L153"),
                    Sync(D1),
                ]
            ),
            // 新規（案 N4）: ServerWins の読み直しが戻す行の親が、実行の範囲外の表（版なし）でローカルに削除されていて止まる
            new(
                "n4-serverwins-restore-out-of-scope-parent",
                [
                    Folder(SV, 155),
                    new AddLabelOp(SV, Direct, "L155", 155, "cap"),
                    Item(SV, 156, folder: 155, label: "L155"),
                ],
                [
                    new DeleteItemOp(D1, Direct, 156),
                    new DeleteLabelOp(D1, Direct, "L155"),
                    Sync(D1, policy: SyncConflictPolicy.ServerWins),
                ]
            ),
            // #23 系: ServerWins が挿入の記録を捨てた後、残ったローカルの行を編集して上げると、blob の無い挿入になる
            new(
                "23-insert-after-discarded-blob-record",
                [Folder(SV, 160)],
                [
                    Item(D1, 161, folder: 160),
                    new ModelSyncOp(
                        D1,
                        ModelSyncKind.Upload,
                        SyncMode.Versioned,
                        SyncConflictPolicy.ServerWins,
                        [],
                        true,
                        500
                    ),
                    new UpdateItemOp(D1, Direct, 161, 160, null, "c-161", "edited"),
                    Sync(D1),
                ]
            ),
            // #25: 日時の主キー（Kind=Utc）のオフライン挿入が、キー文字列の食い違いで捨てられる
            new(
                "25-datetime-key-utc",
                [Folder(SV, 95), Item(SV, 96, folder: 95)],
                [
                    new AddEventOp(
                        D1,
                        Direct,
                        new DateTime(2026, 2, 1, 8, 0, 0, DateTimeKind.Utc).AddTicks(1234567),
                        96,
                        "utc"
                    ),
                    Sync(D1),
                ]
            ),
            // #25: 同じ形で Kind=Local
            new(
                "25-datetime-key-local",
                [Folder(SV, 97), Item(SV, 98, folder: 97)],
                [
                    new AddEventOp(
                        D1,
                        Direct,
                        new DateTime(2026, 2, 1, 8, 0, 0, DateTimeKind.Local).AddTicks(7654321),
                        98,
                        "local"
                    ),
                    Sync(D1),
                ]
            ),
            // #22: 強制上書き（後勝ち）の後、サーバーで別の書き手が書いた blob が降りず食い違ったまま
            new(
                "22-forced-overwrite-hides-server-blob",
                [Folder(SV, 120), Item(SV, 121, folder: 120)],
                [
                    new WritePayloadOp(SV, 121, "0C0D0E0F"),
                    new UpdateItemOp(D1, Direct, 121, 120, null, "c-121", "edited"),
                    Sync(D1, mode: SyncMode.LastWriteWins),
                ]
            ),
            // #14: コピー待ちの blob の元の行がサーバーで消えていると、NOT NULL の除外列へ NULL を書いて毎回止まる
            // （ローカルの未送信のイベントが品目を参照して残す＝ダウンロードの前の削除伝搬で行が先に消えないように）
            new(
                "14-owed-blob-source-gone",
                [Folder(SV, 170), Item(SV, 171, folder: 170)],
                [
                    new WritePayloadOp(SV, 171, "0A0A0A0A"),
                    new ArmFaultOp(D1, ModelFaultKind.BlobDownload),
                    Sync(D1),
                    new DeleteItemOp(SV, Direct, 171),
                    new AddEventOp(
                        D1,
                        Direct,
                        new DateTime(2026, 4, 1, 9, 0, 0).AddTicks(1),
                        171,
                        "keep"
                    ),
                    Sync(D1),
                ]
            ),
            // #16: 失敗した Write{列}Async は、トリガーの記録も書き込みと一緒に巻き戻るので何も残さず、blob を持たない端末
            // （コピーに失敗して空のまま）がサーバーの blob を空で上書きしない
            new(
                "16-failed-write-record-overwrites-blob",
                [Folder(SV, 175)],
                [
                    Item(SV, 176, folder: 175),
                    new ArmFaultOp(D1, ModelFaultKind.BlobDownload),
                    Sync(D1),
                    new WritePayloadOp(D1, 176, "0B0B0B0B") { ExpectFailure = true },
                    Sync(D1),
                ]
            ),
            // #16: 失敗した更新（After フックの例外）は、トリガーの記録も同じトランザクションで巻き戻るので、LocalWins の
            // 同期が古い内容でサーバーの他者の更新を戻さない
            new(
                "16-failed-update-record-reverts-row",
                [Folder(SV, 210, name: "base")],
                [
                    new ArmFaultOp(D1, ModelFaultKind.LocalAfterSave),
                    new UpdateFolderOp(D1, ModelWriteVia.Graph, 210, null, "d1"),
                    new UpdateFolderOp(SV, Direct, 210, null, "sv"),
                    Sync(D1, policy: SyncConflictPolicy.LocalWins),
                ]
            ),
            // #16: 失敗した Write{列}Async は記録を残さないので、LocalWins の同期が古い blob でサーバーの他者の blob を戻さない
            new(
                "16-failed-blob-write-record-reverts-blob",
                [Folder(SV, 212), Item(SV, 213, folder: 212)],
                [
                    new WritePayloadOp(D1, 213, "0D0D0D0D") { ExpectFailure = true },
                    new WritePayloadOp(SV, 213, "0E0E0E0E"),
                    Sync(D1, policy: SyncConflictPolicy.LocalWins),
                ]
            ),
            // #16: 失敗した Write{列}Async は記録を残さないので、中身の変わらない書き込みが上がって版を進め、別の端末に偽の
            // 競合を出すことが無い
            new(
                "16-failed-blob-write-record-spurious-conflict",
                [Folder(SV, 214), Item(SV, 215, folder: 214)],
                [
                    new WritePayloadOp(D1, 215, "0F0F0F0F") { ExpectFailure = true },
                    Sync(D1),
                    new UpdateItemOp(D2, Direct, 215, 214, null, "c-215", "d2"),
                    Sync(D2),
                ]
            ),
            // 新規（案 N5）: 版なしの表の削除が DeleteRefusedOnServer になると、どのポリシーでも決着しない（ServerWins は
            // Versioned の実行で版なしの表を範囲外にし、後勝ちの実行はポリシーを見ない）
            new(
                "n5-versionless-delete-refused-never-settles",
                [Folder(SV, 216), new AddLabelOp(SV, Direct, "L216", 216, "cap")],
                [
                    new DeleteLabelOp(D1, Direct, "L216"),
                    Item(SV, 217, folder: 216, label: "L216"),
                    Sync(D1, mode: SyncMode.LastWriteWins),
                ]
            ),
            // N5: 同じ形で、静止化の ServerWins を通る前に決着しない形（キーだけのスタブの削除〔#27〕でサーバーに残った行が
            // ラベルを参照し続ける。種 1157 の操作の列を縮めたもの）
            new(
                "n5-versionless-delete-refused-after-stub",
                [
                    Folder(SV, 218),
                    new AddLabelOp(SV, Direct, "L218", 218, "cap"),
                    new AddLabelOp(SV, Direct, "L219", 218, "cap"),
                    Item(SV, 219, folder: 218, label: "L218"),
                    Item(SV, 220, folder: 218, label: "L218"),
                ],
                [
                    new UpdateItemOp(D2, ModelWriteVia.Graph, 219, 218, "L219", "c-219", "d2"),
                    new DeleteStubOp(D1, ModelTables.Items, "220"),
                    new ModelSyncOp(
                        D2,
                        ModelSyncKind.Upload,
                        SyncMode.Versioned,
                        SyncConflictPolicy.Collect,
                        [],
                        true,
                        3
                    ),
                    Sync(D1, excluded: [ModelTables.Folders]),
                    new DeleteLabelOp(D1, Direct, "L218"),
                ]
            ),
            // #23: LocalWins の復活の挿入が記録の列しか送らず、サーバーの行が blob の無いまま作り直される
            new(
                "23-localwins-resurrect-without-blob",
                [Folder(SV, 180), Item(SV, 181, folder: 180)],
                [
                    new UpdateItemOp(D1, Direct, 181, 180, null, "c-181", "edited"),
                    new DeleteItemOp(SV, Direct, 181),
                    Sync(D1, policy: SyncConflictPolicy.LocalWins),
                ]
            ),
            // #27: キーだけのスタブで消した削除が黙って捨てられ、サーバーに行が残る
            new(
                "27-key-only-stub-delete",
                [Folder(SV, 190), Item(SV, 191, folder: 190)],
                [new DeleteStubOp(D1, ModelTables.Items, "191"), Sync(D1)]
            ),
            // #27: 同期の後もメモリに持っていた実体（挿入したときのもの）で消した削除が黙って捨てられる
            new(
                "27-held-object-delete",
                [Folder(SV, 192)],
                [
                    new AddItemOp(
                        D1,
                        ModelWriteVia.Graph,
                        193,
                        192,
                        null,
                        "c-193",
                        "t193",
                        "0C0C0C0C"
                    ),
                    Sync(D1),
                    new DeleteHeldOp(D1, ModelTables.Items, "193"),
                    Sync(D1),
                ]
            ),
            // #28: BeforeSaveAsync で主キーを決めるフックがあっても、トリガーは DB に書いた行のキー（フックが決めた後のキー）を
            // 記録するので、行は両側に残る
            new(
                "28-hook-assigns-key",
                [Folder(SV, 195)],
                [
                    new ArmFaultOp(D1, ModelFaultKind.HookRekey),
                    new AddFolderOp(D1, ModelWriteVia.Graph, 196, 195, "rekeyed"),
                    Sync(D1),
                ]
            ),
            // rs6 の対照: サーバーに一度も届いていない行をオフラインで作り・消し・作り直しても、削除の記録は版を持たない
            // ので挿入のまま上がる（作り直しを Update 経路へ回す規則が、偽の競合を出さない）
            new(
                "rs6-offline-insert-delete-insert-stays-insert",
                [Folder(SV, 500)],
                [
                    Item(D1, 501, folder: 500),
                    new DeleteItemOp(D1, Direct, 501),
                    new AddItemOp(D1, Direct, 501, 500, null, "c-501b", "again", "0A0B0501"),
                    Sync(D1),
                    new ExpectLocalOp(
                        SV,
                        ModelTables.Items,
                        "501",
                        "folder=500 label=null code=c-501b title=again"
                    ),
                ]
            ),
            // rs6: 作り直しの間にサーバーで行が更新されていれば、その版でガードした更新は ModifiedOnServer になる（本物の競合）
            new(
                "rs6-reinsert-after-server-update-conflicts",
                [Folder(SV, 502), Item(SV, 503, folder: 502)],
                [
                    new DeleteItemOp(D1, Direct, 503),
                    new AddItemOp(D1, Direct, 503, 502, null, "c-503", "again", "0A0B0503"),
                    new UpdateItemOp(SV, Direct, 503, 502, null, "c-503", "sv"),
                    Sync(D1),
                    new ExpectLocalOp(
                        SV,
                        ModelTables.Items,
                        "503",
                        "folder=502 label=null code=c-503 title=sv"
                    ),
                ]
            ),
            // 3r rs #6: オフラインで削除して同じキーで作り直すと、偽の DuplicateOnServer になる
            new(
                "rs6-offline-delete-reinsert",
                [Folder(SV, 198)],
                [
                    new DeleteFolderOp(D1, Direct, 198),
                    new AddFolderOp(D1, Direct, 198, null, "again"),
                    Sync(D1),
                ]
            ),
            // 対照（失敗しない）: 失敗の注入の後の同期が取り直して収束する。乱数の種では、取り直しの不具合が既知の失敗と
            // 同じ署名（blob の食い違いなど）に吸い込まれて見えないことがあるので、取り直しそのものを単独で確かめる
            new(
                "retry-blob-download-copy",
                [Folder(SV, 230), Item(SV, 231, folder: 230)],
                [
                    new WritePayloadOp(SV, 231, "10101010"),
                    new ArmFaultOp(D1, ModelFaultKind.BlobDownload),
                    Sync(D1),
                    Sync(D1),
                ]
            ),
            new(
                "retry-blob-upload-copy",
                [Folder(SV, 232), Item(SV, 233, folder: 232)],
                [
                    new WritePayloadOp(D1, 233, "11111111"),
                    new ArmFaultOp(D1, ModelFaultKind.BlobUpload),
                    Sync(D1),
                    Sync(D1),
                ]
            ),
            new(
                "retry-server-write",
                [Folder(SV, 234)],
                [
                    new UpdateFolderOp(D1, Direct, 234, null, "d1"),
                    Item(D1, 235, folder: 234),
                    new ArmFaultOp(D1, ModelFaultKind.ServerWrite),
                    Sync(D1),
                    Sync(D1),
                ]
            ),
            new(
                "retry-server-fetch",
                [Folder(SV, 236)],
                [
                    new UpdateFolderOp(SV, Direct, 236, null, "sv"),
                    Item(SV, 237, folder: 236),
                    new ArmFaultOp(D1, ModelFaultKind.ServerFetch),
                    Sync(D1),
                    Sync(D1),
                ]
            ),
            // 対照（失敗しない）: フックが飛ばした書き込みは DB に書かれず、トリガーは記録しないので、同期は何も変えない
            new(
                "hook-skip-changes-nothing",
                [Folder(SV, 238, name: "base")],
                [
                    new ArmFaultOp(D1, ModelFaultKind.HookSkip),
                    new UpdateFolderOp(D1, ModelWriteVia.Graph, 238, null, "skipped"),
                    new UpdateFolderOp(SV, Direct, 238, null, "sv"),
                    Sync(D1),
                ],
                state =>
                    state.Folders[238].Name == "sv"
                        ? null
                        : $"folder 238: {state.Folders[238].Name}"
            ),
            // 新規（案 N10）: フックが飛ばした書き込み（Before が false＝例外にならない）は DB に書かれず、トリガーは記録しない
            // ので、中身の変わらない書き込みが上がって版を進め、別の端末に偽の ModifiedOnServer を出すことが無い（種 887・1834 の形）
            new(
                "n10-hook-skip-record-spurious-conflict",
                [Folder(SV, 495)],
                [
                    new ArmFaultOp(D2, ModelFaultKind.HookSkip),
                    new UpdateFolderOp(D2, ModelWriteVia.Graph, 495, null, "skipped"),
                    Sync(D2),
                    new UpdateFolderOp(D1, Direct, 495, null, "d1"),
                    Sync(D1),
                ]
            ),
            // 新規（案 N10）: 同じ形で後勝ち。飛ばした書き込みは記録されないので、後勝ちの同期が古い内容でサーバーの他者の更新を
            // 戻さない（種 1766 の形）
            new(
                "n10-hook-skip-record-reverts-row",
                [Folder(SV, 496)],
                [
                    new ArmFaultOp(D1, ModelFaultKind.HookSkip),
                    new UpdateFolderOp(D1, ModelWriteVia.Graph, 496, null, "skipped"),
                    new UpdateFolderOp(SV, Direct, 496, null, "sv"),
                    Sync(D1, mode: SyncMode.LastWriteWins),
                ]
            ),
            // 新規（案 N10）: 同じ形で、飛ばした更新は記録されないので、後勝ちの同期が別の端末の削除の後で行を作り直さない
            // （種 726 の形）
            new(
                "n10-hook-skip-record-resurrects-deleted-row",
                [Folder(SV, 507), new AddLabelOp(SV, Direct, "L507", 507, "cap")],
                [
                    new ArmFaultOp(D2, ModelFaultKind.HookSkip),
                    new UpdateLabelOp(D2, ModelWriteVia.Graph, "L507", 507, "skipped"),
                    new DeleteLabelOp(D1, Direct, "L507"),
                    Sync(D1, mode: SyncMode.LastWriteWins),
                    Sync(D2, mode: SyncMode.LastWriteWins),
                ]
            ),
            // N11（種 163・1983 の形）: 後勝ち＋ServerWins のランが、サーバーに断られた削除を決着させた（記録を捨てて行を戻した）
            // 後で、同じランのダウンロードが例外で終わる。決着は例外の Data で届き、モデルは消えた記録を捨てた行とみなす
            new(
                "thrown-serverwins-run-hides-settlement",
                [Folder(SV, 508), new AddLabelOp(SV, Direct, "L508", 508, "cap")],
                [
                    new DeleteLabelOp(D1, Direct, "L508"),
                    Item(SV, 509, folder: 508, label: "L508"),
                    new ArmFaultOp(D1, ModelFaultKind.BlobDownload),
                    Sync(D1, mode: SyncMode.LastWriteWins, policy: SyncConflictPolicy.ServerWins),
                    // 例外の Data が、例外の前に決着させた行を運ぶ（N11 の案 2）
                    new ExpectLocalRowChangeOp(
                        D1,
                        ModelTables.Labels,
                        "L508",
                        SyncLocalRowChangeReason.DiscardedByServerWins
                    ),
                ]
            ),
            // #23: 挿入になったアップロードの blob の送信が失敗しても、次のランが blob を送る（挿入で全列を送る規則を、
            // 次のランの更新の経路まで持ち越す。種 491・982・1407 の形）
            new(
                "23-inserted-row-blob-retry",
                [Folder(SV, 510), Item(SV, 511, folder: 510)],
                [
                    new DeleteItemOp(D2, Direct, 511),
                    new UpdateItemOp(D1, Direct, 511, 510, null, "c-511", "d1"),
                    Sync(D2, mode: SyncMode.LastWriteWins),
                    new ArmFaultOp(D1, ModelFaultKind.BlobUpload),
                    Sync(D1, mode: SyncMode.LastWriteWins),
                    Sync(D1, mode: SyncMode.LastWriteWins),
                    new ExpectPayloadOp(SV, 511, "0A0B01FF"),
                ]
            ),
            // N12: blob を書いた端末のアップロードが blob の送信で失敗し、その間に別の端末が行を更新すると、
            // 再送は版の競合になり、静止化の ServerWins が書き込みを捨てて blob は空のままそろう（行の単位の勝ち負け＝O2。
            // モデルの blob の表明は、書き手の競合と ServerWins の破棄を見ていない。種 1054・971 の形）
            new(
                "n12-blob-writer-conflicted-blob-empty",
                [Folder(SV, 512)],
                [
                    new AddItemOp(
                        D2,
                        ModelWriteVia.Graph,
                        513,
                        512,
                        null,
                        "c-513",
                        "t513",
                        "0C0C0C0C"
                    ),
                    new ArmFaultOp(D2, ModelFaultKind.BlobUpload),
                    Sync(D2),
                    Sync(D1),
                    new UpdateItemOp(D1, Direct, 513, 512, null, "c-513", "d1"),
                    Sync(D1),
                ]
            ),
            // N12: blob を書いた端末がその行を消し、別の端末の編集が後勝ちで行を作り直すと、作り直した端末の
            // blob が入る（挿入は全列を送る＝#23）。モデルは、消した端末の blob を期待する（種 477・672・1068 の形）
            new(
                "n12-blob-write-then-delete-resurrected",
                [Folder(SV, 514), Item(SV, 515, folder: 514)],
                [
                    new WritePayloadOp(D1, 515, "0E0E0E0E"),
                    new DeleteItemOp(D1, Direct, 515),
                    new UpdateItemOp(D2, Direct, 515, 514, null, "c-515", "d2"),
                    Sync(D1, mode: SyncMode.LastWriteWins),
                    Sync(D2, mode: SyncMode.LastWriteWins),
                ]
            ),
            // N11 の別の形（種 647・1826）: 後勝ち＋ServerWins のランが、親の無いためにサーバーに断られた追加を決着させ
            // （記録を捨ててローカルの行も消す）、同じランのダウンロードが例外で終わると、その決着が呼び出し側から見えない
            new(
                "thrown-serverwins-run-hides-settled-insert",
                [Folder(SV, 516), Folder(SV, 518)],
                [
                    Folder(D1, 517, parent: 516),
                    new DeleteFolderOp(SV, Direct, 516),
                    Item(SV, 519, folder: 518),
                    new ArmFaultOp(D1, ModelFaultKind.BlobDownload),
                    Sync(D1, mode: SyncMode.LastWriteWins, policy: SyncConflictPolicy.ServerWins),
                ]
            ),
            // N12（種 982 の形）: 消された品目を後勝ちの編集が作り直し、その挿入の blob の送信が失敗する。サーバーには blob の
            // 空な行が残り、その後のサーバーの更新で、作り直した端末の記録は競合になって ServerWins に捨てられる（行の単位の
            // 勝ち負け）。作り直した端末を blob の書き手に数え、その記録が捨てられたことを根拠に見逃す
            new(
                "n12-recreated-row-blob-failed-then-discarded",
                [Folder(SV, 534), Item(SV, 535, folder: 534)],
                [
                    new DeleteItemOp(D2, Direct, 535),
                    new UpdateItemOp(D1, Direct, 535, 534, null, "c-535", "d1"),
                    Sync(D2, mode: SyncMode.LastWriteWins),
                    new ArmFaultOp(D1, ModelFaultKind.BlobUpload),
                    Sync(D1, mode: SyncMode.LastWriteWins, policy: SyncConflictPolicy.LocalWins),
                    new UpdateItemOp(SV, Direct, 535, 534, null, "c-535", "sv"),
                ]
            ),
            // #27 系: blob を書いた行をキーだけのスタブで消すと、削除が黙って捨てられ、書いた blob も上がらない（種 477 の形）
            new(
                "27-stub-delete-after-blob-write",
                [Folder(SV, 497), Item(SV, 498, folder: 497)],
                [
                    new WritePayloadOp(D1, 498, "0D0D0D0D"),
                    new DeleteStubOp(D1, ModelTables.Items, "498"),
                    Sync(D1),
                ]
            ),
            // #19: varchar のキー × SQL_* 照合順序で、キー順のページングが行を黙って飛ばさない（SQL Server でだけ起きていた＝
            // '-' を ORDER BY は文字として並べ、nvarchar で束縛した @afterKey との比較は無視する。@afterKey を列の型へキャストする）
            new(
                "19-varchar-key-paging-skips-rows",
                [Folder(SV, 240)],
                [
                    new AddLabelOp(SV, Direct, "a-c", 240, "first"),
                    new AddLabelOp(SV, Direct, "ab", 240, "second"),
                    Sync(D1, mode: SyncMode.LastWriteWins, batch: 1),
                    // 静止化はバッチ 500＝1 ページで取り切って食い違いを消すので、ページングした直後のローカルを確かめる
                    new ExpectLocalOp(D1, ModelTables.Labels, "ab", "folder=240 caption=second"),
                ]
            ),
            // 対照: 同じ形で Kind=Unspecified（キーの文字列が読み戻しと一致する＝失敗しない）
            new(
                "25-datetime-key-unspecified",
                [Folder(SV, 99), Item(SV, 100, folder: 99)],
                [
                    new AddEventOp(
                        D1,
                        Direct,
                        new DateTime(2026, 2, 1, 8, 0, 0, DateTimeKind.Unspecified).AddTicks(
                            1111111
                        ),
                        100,
                        "plain"
                    ),
                    Sync(D1),
                ]
            ),
        };

        list.AddRange(PolicyScenarios());
        list.AddRange(UniqueValueTakenScenarios());
        list.AddRange(UniqueSpellingScenarios());
        list.AddRange(TransientFaultScenarios());
        list.AddRange(UniqueValueReassignScenarios());
        list.AddRange(InterruptScenarios());
        list.AddRange(ServerInterruptScenarios());
        list.AddRange(EngineBasicScenarios());
        list.AddRange(EngineForeignKeysScenarios());
        list.AddRange(CrossTableCycleScenarios());
        list.AddRange(EnginePropagationLwwScenarios());
        list.AddRange(EngineConflictsScenarios());
        list.AddRange(EngineRefreshScenarios());
        list.AddRange(EngineBlobsScenarios());
        list.AddRange(EngineRekeyScenarios());
        list.AddRange(EngineDeepChainScenarios());
        list.AddRange(EngineLargeDownloadScenarios());
        list.AddRange(JudgeScenarios());

        return list;
    }

    /// <summary>割り込みの形：未送信の記録がある品目の更新</summary>
    public const string UpdatePendingShape = "update-pending";

    /// <summary>割り込みの形：未送信の記録がある品目の削除</summary>
    public const string DeletePendingShape = "delete-pending";

    /// <summary>割り込みの形：消して作り直した（削除の版を持つ記録がある）品目の再削除（4m-D1 の形）</summary>
    public const string DeleteRecreatedShape = "delete-recreated";

    /// <summary>割り込みの形：消して作り直した（削除の版を持つ記録がある）品目の更新</summary>
    public const string UpdateRecreatedShape = "update-recreated";

    /// <summary>割り込みの形：未送信の削除がある品目の作り直し（P5-2 の S1・先行の D5 の形）</summary>
    public const string RecreateDeletedShape = "recreate-deleted";

    /// <summary>割り込みの形：未送信の blob の書き込みがある品目の更新（P5-2 の S2 の形）</summary>
    public const string UpdateBlobWrittenShape = "update-blob-written";

    /// <summary>割り込みの形：未送信の blob の書き込みがある品目の削除</summary>
    public const string DeleteBlobWrittenShape = "delete-blob-written";

    /// <summary>割り込みの行の前段（割り込む前に、品目 702 へ端末がしておく未送信の書き込み）</summary>
    public enum InterruptPrelude
    {
        /// <summary>更新</summary>
        Update,

        /// <summary>削除して同じキーで作り直す（削除の版を持つ記録が残る）</summary>
        DeleteRecreate,

        /// <summary>削除（行が無い）</summary>
        Delete,

        /// <summary>除外した blob の列の書き込み</summary>
        WriteBlob,
    }

    /// <summary>割り込みの行の、割り込んで差し込む書き込み</summary>
    public enum InterruptWrite
    {
        /// <summary>更新</summary>
        Update,

        /// <summary>削除</summary>
        Delete,

        /// <summary>同じキーでの作り直し</summary>
        Recreate,
    }

    /// <summary>
    /// 前段と割り込みの書き込みの組が起こり得るか（原理的に起こり得ない組だけを外す：行が無いのに更新・削除する組と、行が
    /// あるのに作り直す組）
    /// </summary>
    public static bool IsPossibleInterruptShape(InterruptPrelude prelude, InterruptWrite write) =>
        (write == InterruptWrite.Recreate) == (prelude == InterruptPrelude.Delete);

    /// <summary>
    /// 割り込みの点とポリシーの組が起こり得るか（Versioned＋ServerWins はサーバーへ書かないので、サーバーへの書き込みの
    /// 直前の点に来ない）
    /// </summary>
    public static bool IsPossibleInterruptPoint(
        ModelInterruptPoint point,
        SyncConflictPolicy policy
    ) =>
        !(
            policy == SyncConflictPolicy.ServerWins
            && point == ModelInterruptPoint.BeforeServerWrite
        );

    /// <summary>割り込みの行のポリシーの軸（Collect と、実行中の書き込みを残す ServerWins）</summary>
    public static IReadOnlyList<SyncConflictPolicy> InterruptPolicies =>
        [SyncConflictPolicy.Collect, SyncConflictPolicy.ServerWins];

    /// <summary>形の名前（前段 × 割り込みの書き込み。4m-D1 からの 3 つの名前を保つ）</summary>
    public static string InterruptShapeName(InterruptPrelude prelude, InterruptWrite write) =>
        (prelude, write) switch
        {
            (InterruptPrelude.Update, InterruptWrite.Update) => UpdatePendingShape,
            (InterruptPrelude.Update, InterruptWrite.Delete) => DeletePendingShape,
            (InterruptPrelude.DeleteRecreate, InterruptWrite.Delete) => DeleteRecreatedShape,
            (InterruptPrelude.DeleteRecreate, InterruptWrite.Update) => UpdateRecreatedShape,
            (InterruptPrelude.Delete, InterruptWrite.Recreate) => RecreateDeletedShape,
            (InterruptPrelude.WriteBlob, InterruptWrite.Update) => UpdateBlobWrittenShape,
            (InterruptPrelude.WriteBlob, InterruptWrite.Delete) => DeleteBlobWrittenShape,
            _ => throw new ArgumentOutOfRangeException(nameof(write), $"{prelude} x {write}"),
        };

    /// <summary>割り込みの形（起こり得る前段 × 割り込みの書き込みの組）</summary>
    /// <remarks>静的な初期化の順（<see cref="All"/> が先に作られる）に依らないよう、毎回作る</remarks>
    public static IReadOnlyList<(
        InterruptPrelude Prelude,
        InterruptWrite Write,
        string Shape
    )> InterruptShapes =>
        [
            .. Enum.GetValues<InterruptPrelude>()
                .SelectMany(prelude =>
                    Enum.GetValues<InterruptWrite>()
                        .Where(write => IsPossibleInterruptShape(prelude, write))
                        .Select(write => (prelude, write, InterruptShapeName(prelude, write)))
                ),
        ];

    /// <summary>割り込みの点 × ポリシー × 形の行（宣言。網羅のテストが起こり得る組の全積を含むことを表明する）</summary>
    public static IReadOnlyList<(
        ModelInterruptPoint Point,
        SyncConflictPolicy Policy,
        InterruptPrelude Prelude,
        InterruptWrite Write,
        string Shape,
        string Name
    )> InterruptCells =>
        [
            .. Enum.GetValues<ModelInterruptPoint>()
                .SelectMany(point =>
                    InterruptPolicies
                        .Where(policy => IsPossibleInterruptPoint(point, policy))
                        .SelectMany(policy =>
                            InterruptShapes.Select(shape =>
                                (
                                    point,
                                    policy,
                                    shape.Prelude,
                                    shape.Write,
                                    shape.Shape,
                                    InterruptName(point, shape.Shape, policy)
                                )
                            )
                        )
                ),
        ];

    /// <summary>
    /// 点 × ポリシー × 形の行の名前（Collect の行は 4m-D1 からの名前のまま。4m-D1 の形は
    /// <see cref="ModelSyncScenarioNames.D1Items"/>）
    /// </summary>
    public static string InterruptName(
        ModelInterruptPoint point,
        string shape,
        SyncConflictPolicy policy = SyncConflictPolicy.Collect
    ) =>
        policy == SyncConflictPolicy.Collect
            ? $"interrupt-{point}-{shape}"
            : $"interrupt-{point}-{shape}-{policy.ToString().ToLowerInvariant()}";

    /// <summary>
    /// 洗い替えの割り込みの点が起こり得るか（洗い替えはサーバーへ書かないので、サーバーへの書き込みの直前の点に来ない）
    /// </summary>
    public static bool IsPossibleRefreshInterruptPoint(ModelInterruptPoint point) =>
        point != ModelInterruptPoint.BeforeServerWrite;

    /// <summary>
    /// 端末の書き手の、前段ありの Force の洗い替えの行（宣言。点 × 形。網羅のテストが起こり得る組の全積を含むことを表明する）
    /// </summary>
    /// <remarks>
    /// 前段の未送信があると Force なしの洗い替えは取得の前に断るので、割り込まれる実行は Force の洗い替え。洗い替えは競合
    /// ポリシーを読まないので、ポリシーの軸を持たない
    /// </remarks>
    public static IReadOnlyList<(
        ModelInterruptPoint Point,
        InterruptPrelude Prelude,
        InterruptWrite Write,
        string Shape,
        string Name
    )> RefreshForceInterruptCells =>
        [
            .. Enum.GetValues<ModelInterruptPoint>()
                .Where(IsPossibleRefreshInterruptPoint)
                .SelectMany(point =>
                    InterruptShapes.Select(shape =>
                        (
                            point,
                            shape.Prelude,
                            shape.Write,
                            shape.Shape,
                            $"interrupt-{point}-{shape.Shape}-refresh-force"
                        )
                    )
                ),
        ];

    /// <summary>前段なしの洗い替えの行の、割り込んで差し込む書き込み</summary>
    public enum InterruptCleanWrite
    {
        /// <summary>サーバーにもある品目の更新</summary>
        Update,

        /// <summary>サーバーにもある品目の削除</summary>
        Delete,

        /// <summary>サーバーに無い新しいキーの品目の挿入</summary>
        Insert,

        /// <summary>洗い替えの前にサーバーの他者が消しておいた品目の削除（端末にはまだ行がある）</summary>
        DeleteGoneOnServer,
    }

    /// <summary>前段なしの洗い替えの行の、割り込みの書き込みの名前</summary>
    public static string InterruptCleanWriteName(InterruptCleanWrite write) =>
        write switch
        {
            InterruptCleanWrite.Update => "update",
            InterruptCleanWrite.Delete => "delete",
            InterruptCleanWrite.Insert => "insert",
            InterruptCleanWrite.DeleteGoneOnServer => "delete-gone-on-server",
            _ => throw new ArgumentOutOfRangeException(nameof(write), write, null),
        };

    /// <summary>
    /// 端末の書き手の、前段なしの Force なしの洗い替えの行（宣言。点 × 割り込みの書き込み。網羅のテストが起こり得る組の全積を
    /// 含むことを表明する）
    /// </summary>
    public static IReadOnlyList<(
        ModelInterruptPoint Point,
        InterruptCleanWrite Write,
        string Name
    )> RefreshCleanInterruptCells =>
        [
            .. Enum.GetValues<ModelInterruptPoint>()
                .Where(IsPossibleRefreshInterruptPoint)
                .SelectMany(point =>
                    Enum.GetValues<InterruptCleanWrite>()
                        .Select(write =>
                            (
                                point,
                                write,
                                $"interrupt-{point}-{InterruptCleanWriteName(write)}-clean-refresh"
                            )
                        )
                ),
        ];

    /// <summary>割り込みの書き手（網羅のテストが書き手ごとの軸の全積を表明する）</summary>
    public enum InterruptWriter
    {
        /// <summary>同期する端末自身（ローカルの書き込み。<see cref="InterruptCells"/>）</summary>
        Device,

        /// <summary>サーバーの他者（サーバーへの書き込み。<see cref="ServerInterruptCells"/>）</summary>
        Server,
    }

    /// <summary>サーバーの書き手の行の前段（端末の同期の前にサーバーの他者がしておく形。対象の行は端末に無いか古い）</summary>
    public enum ServerInterruptPrelude
    {
        /// <summary>
        /// フォルダー p（800）と p の子フォルダー c（801）を作り、p を更新する。端末のバッチでは c が p より前に来る（p は端末に
        /// 無い）。エンジンは同じ適用の中で両方を書き、外部キーは適用の終わりに確かめる
        /// </summary>
        ParentAfterChildSelfRef,

        /// <summary>
        /// フォルダー p（800）と p の下の品目（811）を作り、p を更新する（対照：親の表が先に降りる）
        /// </summary>
        ParentAfterChildCrossTable,

        /// <summary>
        /// 端末が持つフォルダー h（820・名前 hx）が名前を手放し、別のフォルダー t（821）がその名前を取り、h をもう一度更新する。
        /// 端末のバッチでは t が h より前に来る（名前はまだ端末の h が持つ）。エンジンは取得した行の中で、値の空かない行を
        /// 後回しにして解く
        /// </summary>
        UniqueHolderAfterTaker,
    }

    /// <summary>サーバーの書き手の行の、割り込んで差し込むサーバーへの書き込み（対象の行 p・h へ）</summary>
    public enum ServerInterruptWrite
    {
        /// <summary>対象の行の更新（名前を p-interrupt に）</summary>
        Update,

        /// <summary>
        /// 対象の行の削除。サーバーの外部キー（NO ACTION）が受け付けるよう、参照する行（子フォルダー c・品目）を先に別の親へ
        /// 移してから消す
        /// </summary>
        Delete,
    }

    /// <summary>サーバーの書き手の行の、割り込まれる実行の種類</summary>
    public enum InterruptRun
    {
        /// <summary>同期</summary>
        Sync,

        /// <summary>洗い替え（端末の書き手は差し込めない。サーバーの書き手は差し込める）</summary>
        Refresh,
    }

    /// <summary>サーバーの書き手の行の後段（割り込まれた実行の後に端末がすること）</summary>
    public enum InterruptFollowUp
    {
        /// <summary>もう一度同期する（サーバーの最新の内容が内容ごと降りる）</summary>
        NextSync,

        /// <summary>対象の行を端末で編集してから同期する（行の状態の基準の版が元の版になる＝割り込みの更新を偽の上書きで消さない）</summary>
        EditThenSync,
    }

    /// <summary>サーバーの書き手の行の、割り込まれた同期のその後の失敗</summary>
    public enum ServerInterruptFault
    {
        /// <summary>失敗しない</summary>
        None,

        /// <summary>
        /// 割り込みの後のサーバーからの次の取得が失敗する（割り込まれた同期は、割り込みの点の取得の後、同じ表の次のバッチの取得で
        /// 例外になる。バッチの大きさは 2）
        /// </summary>
        NextFetchFails,
    }

    /// <summary>サーバーの書き手の行の対象の行（前段が古いまま端末へ書く行）のキー</summary>
    public static int ServerInterruptTargetId(ServerInterruptPrelude prelude) =>
        prelude == ServerInterruptPrelude.UniqueHolderAfterTaker ? 820 : 800;

    /// <summary>
    /// サーバーの書き手の行の組が起こり得るか（原理的に起こり得ない組だけを外す：サーバーへの書き込みの直前の点は、端末が送るものの
    /// 無い形なので来ない／消した行は端末で編集できない）。次の取得の失敗は、割り込まれた実行が取得の後の点のバッチ（割り込みより
    /// 古い写し）を取得してから同じ表の次の取得で例外になる窓の水準なので、その窓がある組（取得の後の点・更新・同期）にだけある。
    /// 取得の前の点は割り込みの後に取得したバッチが新しい写しを持ち、削除は対象の行が残らず、洗い替えは同期と別の経路なので、
    /// どれも窓が無い
    /// </summary>
    /// <remarks>
    /// 次の取得の失敗 × 前段 <c>parent-after-child-*</c> × 編集してから同期も起こり得ない：対象の行（親のフォルダー 800）は
    /// 前段でサーバーに作られ、実行の前の端末に無い。取得が失敗した実行は何も適用しない（エンジンは全部を取得してから 1 つの
    /// トランザクションで適用する）ので、実行の後も端末に無く、端末で編集できない（前段 <c>unique-holder-after-taker</c> の対象の行
    /// 820 は初期データにあって前から端末に在るので、編集できる）。塊を確定した後に次の取得が失敗する窓は、塊ごとに確定する経路にだけ
    /// あり、table:SyncEngineFixed の行 chunk-failure-between-chunks-keeps-first-chunk-and-next-sync-resumes・
    /// chunk-failure-after-carry-keeps-resume-point-before-carried-row・
    /// chunk-stale-row-then-fetch-failure-then-device-edit-collect-reports-conflict・
    /// chunk-stale-row-then-fetch-failure-then-device-edit-serverwins-restores が持つ。
    /// この外し方は、取得が失敗した 1 回で全部の道の実行は何も適用しない、という仕様に依る（この仕様が変わると、この組は起こり
    /// 得るようになる）。仕様を守る行は table:SyncEngineFixed の sync-fetch-failure-leaves-device-as-before（同期）と
    /// refresh-fetch-failure-leaves-device-as-before（洗い替え）で、取得の失敗の後の端末の行・未送信・行の状態の表・再開点が
    /// 実行の前と同じであることを表明する
    /// </remarks>
    public static bool IsPossibleServerInterrupt(
        ModelInterruptPoint point,
        ServerInterruptPrelude prelude,
        ServerInterruptWrite write,
        InterruptRun run,
        InterruptFollowUp followUp,
        ServerInterruptFault fault
    ) =>
        point != ModelInterruptPoint.BeforeServerWrite
        && (write == ServerInterruptWrite.Update || followUp == InterruptFollowUp.NextSync)
        && (
            fault == ServerInterruptFault.None
            || point == ModelInterruptPoint.AfterServerFetchBeforeApply
                && write == ServerInterruptWrite.Update
                && run == InterruptRun.Sync
                && !(
                    followUp == InterruptFollowUp.EditThenSync
                    && prelude != ServerInterruptPrelude.UniqueHolderAfterTaker
                )
        );

    /// <summary>サーバーの書き手の行の前段の名前</summary>
    public static string ServerInterruptPreludeName(ServerInterruptPrelude prelude) =>
        prelude switch
        {
            ServerInterruptPrelude.ParentAfterChildSelfRef => "parent-after-child-selfref",
            ServerInterruptPrelude.ParentAfterChildCrossTable => "parent-after-child-cross-table",
            _ => "unique-holder-after-taker",
        };

    /// <summary>
    /// サーバーの書き手の行の名前（<c>interrupt-server-{点}-{前段}-{書き込み}-{後段}[-fetch-fails][-{ポリシー}][-refresh]</c>。
    /// 端末の書き手の行の <c>interrupt-{点}-{形}</c> とぶつからない）
    /// </summary>
    public static string ServerInterruptName(
        ModelInterruptPoint point,
        ServerInterruptPrelude prelude,
        ServerInterruptWrite write,
        InterruptFollowUp followUp,
        SyncConflictPolicy policy,
        InterruptRun run,
        ServerInterruptFault fault = ServerInterruptFault.None
    ) =>
        $"interrupt-server-{point}-{ServerInterruptPreludeName(prelude)}-{write.ToString().ToLowerInvariant()}-"
        + (followUp == InterruptFollowUp.NextSync ? "next-sync" : "edit-sync")
        + (fault == ServerInterruptFault.NextFetchFails ? "-fetch-fails" : "")
        + (policy == SyncConflictPolicy.Collect ? "" : $"-{policy.ToString().ToLowerInvariant()}")
        + (run == InterruptRun.Refresh ? "-refresh" : "");

    /// <summary>
    /// サーバーの書き手の行（宣言。網羅のテストが起こり得る組の全積を含むことを表明する）：点 × ポリシー × 前段 × 書き込み ×
    /// 実行の種類 × 後段 × その後の失敗
    /// </summary>
    public static IReadOnlyList<(
        ModelInterruptPoint Point,
        SyncConflictPolicy Policy,
        ServerInterruptPrelude Prelude,
        ServerInterruptWrite Write,
        InterruptRun Run,
        InterruptFollowUp FollowUp,
        ServerInterruptFault Fault,
        string Name
    )> ServerInterruptCells =>
        [
            .. Enum.GetValues<ModelInterruptPoint>()
                .SelectMany(point =>
                    InterruptPolicies.SelectMany(policy =>
                        Enum.GetValues<ServerInterruptPrelude>()
                            .SelectMany(prelude =>
                                Enum.GetValues<ServerInterruptWrite>()
                                    .SelectMany(write =>
                                        Enum.GetValues<InterruptRun>()
                                            .SelectMany(run =>
                                                Enum.GetValues<InterruptFollowUp>()
                                                    .SelectMany(followUp =>
                                                        Enum.GetValues<ServerInterruptFault>()
                                                            .Where(fault =>
                                                                IsPossibleServerInterrupt(
                                                                    point,
                                                                    prelude,
                                                                    write,
                                                                    run,
                                                                    followUp,
                                                                    fault
                                                                )
                                                            )
                                                            .Select(fault =>
                                                                (
                                                                    point,
                                                                    policy,
                                                                    prelude,
                                                                    write,
                                                                    run,
                                                                    followUp,
                                                                    fault,
                                                                    ServerInterruptName(
                                                                        point,
                                                                        prelude,
                                                                        write,
                                                                        followUp,
                                                                        policy,
                                                                        run,
                                                                        fault
                                                                    )
                                                                )
                                                            )
                                                    )
                                            )
                                    )
                            )
                    )
                ),
        ];

    /// <summary>
    /// サーバーの書き手の行：端末の同期か洗い替えが、サーバーから取得した行を適用する前（またはその取得の前）に、サーバーの他者が
    /// 対象の行を書き換える。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 欠陥の形は前段 <see cref="ServerInterruptPrelude.ParentAfterChildSelfRef"/>（バッチで子が親より前に来る）と
    /// <see cref="ServerInterruptPrelude.UniqueHolderAfterTaker"/>（バッチで値を取る行が持ち主より前に来る）× 取得の後の点：
    /// 対象の行を待つ行のために、エンジンが対象の行をサーバーから読み直して基準の版を割り込みの後の新しい版にし、続けて同じ
    /// 実行がバッチの古い写しで内容を書く。そうなると、次の実行は新しい版を自分の折り返しとみなして版だけを写し、端末は古い
    /// 内容のまま残る（収束しない）。その後の端末の編集は新しい版を元の版にして、サーバーの新しい内容を競合なしに上書きする
    /// （汎用の「消失なし」は拾えないので、後段の期待の操作で表明する）。
    /// </para>
    /// <para>
    /// 後段の期待（更新の行）：取得の後の点では、次の同期がサーバーの版を内容ごと降ろし（downloaded=1）、編集してから同期すると
    /// Collect は ModifiedOnServer の競合になる。取得の前の点では、割り込まれた実行が新しい版を降ろしているので、次の同期は何も
    /// 降ろさず、Collect の編集はそのまま上がる。ServerWins は点に依らず端末の編集を捨ててサーバーの内容に戻す（Versioned＋
    /// ServerWins は範囲の未送信をすべて捨てる）。削除の行は、子フォルダーを null の親へ・
    /// 品目を別のフォルダー（812）へ移してから対象の行を消す（サーバーの外部キー〔NO ACTION〕が削除を受け付けるため）。
    /// </para>
    /// <para>
    /// 洗い替えも同期と同じ後段の期待を持つ。洗い替えは表を空にせず行を置き換えるので、持ち主の前段 × 更新 × 取得の前の点では、上限を実行の始めに
    /// 固定するサーバー役で割り込みの版が最初の取得に入らなくても、値を取る行がまだ値を持つ対象の行で保留になり、上限を取り直した
    /// もう 1 回の取得が対象の行の新しい版を同じ洗い替えに入れる（<see cref="WhenServerFixesCeilingOp"/> の枝）。
    /// </para>
    /// <para>
    /// 次の取得の失敗の行（<see cref="ServerInterruptFault.NextFetchFails"/>）は、割り込まれた同期のバッチの大きさを 2 にし、
    /// 取得の後の点のバッチの後の、同じ表の次のバッチの取得を失敗させる。後段は同期の行と同じ期待で見る（降ろした数は前段で
    /// 違うので見ない）。
    /// </para>
    /// </remarks>
    private static IEnumerable<SyncModelScenario> ServerInterruptScenarios()
    {
        foreach (
            var (point, policy, prelude, write, run, followUp, fault, name) in ServerInterruptCells
        )
        {
            var target = ServerInterruptTargetId(prelude);
            List<ModelWriteOp> setup = [Folder(SV, 812)];
            List<ModelOp> ops = [];
            List<ModelWriteOp> interrupt = [];

            switch (prelude)
            {
                case ServerInterruptPrelude.ParentAfterChildSelfRef:
                    ops.Add(Folder(SV, 800));
                    ops.Add(Folder(SV, 801, parent: 800));
                    ops.Add(new UpdateFolderOp(SV, Direct, 800, null, "p-server"));

                    if (write == ServerInterruptWrite.Delete)
                    {
                        interrupt.Add(new UpdateFolderOp(SV, Direct, 801, null, "f801"));
                    }

                    break;

                case ServerInterruptPrelude.ParentAfterChildCrossTable:
                    ops.Add(Folder(SV, 800));
                    ops.Add(Item(SV, 811, folder: 800));
                    ops.Add(new UpdateFolderOp(SV, Direct, 800, null, "p-server"));

                    if (write == ServerInterruptWrite.Delete)
                    {
                        interrupt.Add(
                            new UpdateItemOp(SV, Direct, 811, 812, null, "c-811", "t811")
                        );
                    }

                    break;

                default:
                    setup.Add(Folder(SV, 820, name: "hx"));
                    setup.Add(Folder(SV, 821, name: "t0"));
                    ops.Add(new UpdateFolderOp(SV, Direct, 820, null, "hy"));
                    ops.Add(new UpdateFolderOp(SV, Direct, 821, null, "hx"));
                    ops.Add(new UpdateFolderOp(SV, Direct, 820, null, "hy2"));
                    break;
            }

            interrupt.Add(
                write == ServerInterruptWrite.Update
                    ? new UpdateFolderOp(SV, Direct, target, null, "p-interrupt")
                    : new DeleteFolderOp(SV, Direct, target)
            );
            var fetchFails = fault == ServerInterruptFault.NextFetchFails;
            ops.Add(
                new ArmInterruptOp(
                    D1,
                    point,
                    interrupt,
                    fetchFails ? ModelFaultKind.ServerFetch : null
                )
            );

            if (fetchFails)
            {
                // 割り込まれた同期は、取得の後の点のバッチ（2 行）の後、同じ表の次のバッチの取得で例外になる
                ops.Add(new ExpectThrowOp(D1));
                ops.Add(Sync(D1, policy: policy, batch: 2));
            }
            else
            {
                ops.Add(
                    run == InterruptRun.Sync
                        ? Sync(D1, policy: policy)
                        : new ModelRefreshOp(D1, SyncMode.LastWriteWins, IncludeBlobs: true)
                );
            }

            // 割り込まれた実行が対象の行のバッチの古い写しを書いたか（取得の後の点）
            var stale = point == ModelInterruptPoint.AfterServerFetchBeforeApply;
            var row = $"{target} parent=null name=p-interrupt";

            // 洗い替え × 持ち主 × 取得の前の点 × 更新：上限を実行の始めに固定するサーバー役（実 SQL Server）では、割り込みの
            // 版は上限より後なので、洗い替えの最初の取得に入らない。エンジンは表を空にしないので、値を取る行がまだ値を持つ対象の
            // 行で保留され、上限を取り直したもう 1 回の取得が対象の行の新しい版を同じ洗い替えに入れる（次の同期は何も降ろさない）。
            // その後は、上限を持たないサーバー役と同じ後段へ進む
            if (
                run == InterruptRun.Refresh
                && point == ModelInterruptPoint.BeforeServerFetch
                && prelude == ServerInterruptPrelude.UniqueHolderAfterTaker
                && write == ServerInterruptWrite.Update
            )
            {
                ops.Add(
                    new WhenServerFixesCeilingOp(
                        [
                            Expect.Rows(D1, ModelTables.Folders).Contains(row),
                            Sync(D1, policy: policy),
                            Expect.Result(D1).Contains("downloaded=0").Absent("conflict *"),
                            Expect.Rows(D1, ModelTables.Folders).Contains(row),
                        ],
                        []
                    )
                );
            }

            if (write == ServerInterruptWrite.Delete)
            {
                ops.Add(Sync(D1, policy: policy));
                ops.Add(Expect.Rows(D1, ModelTables.Folders).Absent($"{target} *"));
            }
            else if (followUp == InterruptFollowUp.NextSync)
            {
                ops.Add(Sync(D1, policy: policy));
                // 次の取得が失敗した行は、降ろしそこねた行の数が前段で違うので、降ろした数を見ずに内容で見る
                ops.Add(
                    fetchFails
                        ? Expect.Result(D1).Absent("conflict *")
                        : Expect
                            .Result(D1)
                            .Contains(stale ? "downloaded=1" : "downloaded=0")
                            .Absent("conflict *")
                );
                ops.Add(Expect.Rows(D1, ModelTables.Folders).Contains(row));
            }
            else
            {
                ops.Add(new UpdateFolderOp(D1, Direct, target, null, "p-local"));
                ops.Add(Sync(D1, policy: policy));
                ops.AddRange(
                    (stale, policy) switch
                    {
                        (false, SyncConflictPolicy.Collect) =>
                        [
                            Expect.Result(D1).Contains("uploaded=1").Absent("conflict *"),
                            Expect
                                .Rows(SV, ModelTables.Folders)
                                .Contains($"{target} parent=null name=p-local"),
                        ],
                        (true, SyncConflictPolicy.Collect) =>
                        [
                            Expect
                                .Result(D1)
                                .Single(
                                    $"conflict {ModelTables.Folders} key={target} op=Upsert reason=ModifiedOnServer *"
                                ),
                            Expect.Rows(SV, ModelTables.Folders).Contains(row),
                        ],
                        _ =>
                        [
                            Expect.Result(D1).Contains("discarded=1").Absent("conflict *"),
                            Expect.Rows(D1, ModelTables.Folders).Contains(row),
                            Expect.Rows(SV, ModelTables.Folders).Contains(row),
                        ],
                    }
                );
            }

            yield return new(name, setup, ops);
        }
    }

    /// <summary>
    /// 4m-D1 と割り込みの点 × 形の行：同期の実行の名前つきの時点（<see cref="ModelInterruptPoint"/>）で、別の流れから端末の書き込みを
    /// 1 回差し込む。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 行は同じ形：端末 1 が品目 701 を編集し（送る順＝変更の順で先頭に来る）、品目 702 に形の書き込み（編集・削除→作り直し）をしてから、
    /// 702 への割り込みの書き込み（更新・削除・作り直し）を点に仕掛けて同期する。どの点も当たるように、アップロードの書き込み（701）・
    /// 取得・1 行以上の差分（アップロードした行の折り返し。ServerWins の行はサーバーの他者が変えた 703）がある形にする。
    /// </para>
    /// <para>
    /// 軸は点 × ポリシー（Collect・ServerWins）× 前段（更新・削除→作り直し・削除・blob の書き込み）× 割り込みの書き込み。外す組は
    /// 原理的に起こり得ないものだけ（<see cref="IsPossibleInterruptShape"/>・<see cref="IsPossibleInterruptPoint"/>）。
    /// P5-2 の S1＝<c>interrupt-BeforeServerWrite-recreate-deleted</c>（計画した削除を送る前の作り直し）、S2＝
    /// <c>interrupt-*-update-blob-written-serverwins</c>（ServerWins の実行中の blob を書いた行の更新）、先行の D5＝
    /// <c>interrupt-*-recreate-deleted-serverwins</c>。S2 の削除の版の枝は <c>interrupt-*-delete-recreated-serverwins</c>・
    /// <c>interrupt-*-update-recreated-serverwins</c>（どれも、ServerWins が適用しなかった行の記録を捨てて落ちていた）。割り込みはサーバー役の包み（SQLite の代役と実
    /// SQL Server の両方）が起こすので、どの行もすべての転送で流れる。
    /// </para>
    /// <para>
    /// 4m-D1＝<c>interrupt-BeforeServerWrite-delete-recreated</c>：送る行を読んだ後・送る前（701 の書き込みの直前）にアプリが 702 を
    /// もう一度消す形。エンジンが作り直しも割り込みの削除も送らずに捨てると、サーバーに 702 が残る。エンジンは、送った行の未送信を
    /// 送る前に読んだ連番のままのときだけ外し、送る巡のたびに端末の行を読み直す（無ければ削除として送る）ので、連番の進んだ 702 は
    /// 未送信のまま残り、後の送信でサーバーが知っている行の削除として送られる。
    /// <c>d1-folder-recreate-delete</c> は同じ形のフォルダー版（rs6-offline-delete-reinsert の作り直しに割り込みを組む）。
    /// </para>
    /// </remarks>
    private static IEnumerable<SyncModelScenario> InterruptScenarios()
    {
        foreach (var (point, policy, prelude, write, _, name) in InterruptCells)
        {
            List<ModelWriteOp> setup =
            [
                Folder(SV, 700),
                Item(SV, 701, folder: 700),
                Item(SV, 702, folder: 700),
            ];
            List<ModelOp> ops = [new UpdateItemOp(D1, Direct, 701, 700, null, "c-701", "a-edited")];

            switch (prelude)
            {
                case InterruptPrelude.Update:
                    ops.Add(new UpdateItemOp(D1, Direct, 702, 700, null, "c-702", "b-offline"));
                    break;

                case InterruptPrelude.DeleteRecreate:
                    ops.Add(new DeleteItemOp(D1, Direct, 702));
                    ops.Add(
                        new AddItemOp(D1, Direct, 702, 700, null, "c-702", "again", "0A0B0702")
                    );
                    break;

                case InterruptPrelude.Delete:
                    ops.Add(new DeleteItemOp(D1, Direct, 702));
                    break;

                default:
                    ops.Add(new WritePayloadOp(D1, 702, "DEADBEEF"));
                    break;
            }

            if (policy == SyncConflictPolicy.ServerWins)
            {
                // ServerWins の実行はサーバーへ書かず、端末の 701 の折り返しも無い。取得が 1 行以上を返す点にも来るよう、
                // サーバーの他者が別の品目 703 を変えておく
                setup.Add(Item(SV, 703, folder: 700));
                ops.Add(new UpdateItemOp(SV, Direct, 703, 700, null, "c-703", "t703-server"));
            }

            ModelWriteOp interrupt = write switch
            {
                InterruptWrite.Update => new UpdateItemOp(
                    D1,
                    Direct,
                    702,
                    700,
                    null,
                    "c-702",
                    "b-interrupt"
                ),
                InterruptWrite.Delete => new DeleteItemOp(D1, Direct, 702),
                _ => new AddItemOp(D1, Direct, 702, 700, null, "c-702", "b-recreated", "0A0B0702"),
            };
            ops.Add(new ArmInterruptOp(D1, point, interrupt));
            ops.Add(Sync(D1, policy: policy));

            yield return new(name, setup, ops);
        }

        foreach (var scenario in RefreshInterruptScenarios())
        {
            yield return scenario;
        }

        yield return new(
            ModelSyncScenarioNames.D1Folders,
            [Folder(SV, 710), Folder(SV, 711)],
            [
                new UpdateFolderOp(D1, Direct, 710, null, "a-edited"),
                new DeleteFolderOp(D1, Direct, 711),
                new AddFolderOp(D1, Direct, 711, null, "again"),
                new ArmInterruptOp(
                    D1,
                    ModelInterruptPoint.BeforeServerWrite,
                    new DeleteFolderOp(D1, Direct, 711)
                ),
                Sync(D1),
            ]
        );
    }

    /// <summary>
    /// 洗い替えの途中の端末の書き込みの行：洗い替えの取得の直前か、取得の後で適用の前に、別の流れから端末が品目へ記録つきで
    /// 1 つ書く。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 前段ありの行（<see cref="RefreshForceInterruptCells"/>）：割り込みの網と同じく、端末 1 が品目 701 を編集し、品目 702 に
    /// 前段の未送信の書き込みをしてから、702 への割り込みの書き込みを点に仕掛けて Force の洗い替え（blob を運ぶ）を流す。
    /// Force の洗い替えは、取得の前に読んだ未送信の行を捨てる行に決め、適用のトランザクションの中で連番がそのときのままの行
    /// だけをサーバーの行で置き換える。701 は置き換わって未送信が外れ、割り込みの書き込みで連番の進んだ 702 は、前段と割り込みの
    /// 書き込みの後の端末の内容（blob を含む。削除なら行が無い）のまま未送信で残る。続く Collect の同期がその内容を上げ、競合は
    /// 無い（サーバーの他者は 702 を書かない）。
    /// </para>
    /// <para>
    /// 前段なしの行（<see cref="RefreshCleanInterruptCells"/>）：未送信の無い端末で Force なしの洗い替え（降ろす行の上限は既定）を
    /// 流し、途中で端末が 702 を更新・削除するか、サーバーに無いキー 705 の品目を作るか、洗い替えの前にサーバーの他者が消して
    /// おいた 702 を消す。洗い替えは断らずに終わり、途中で書いた行は端末の内容のまま未送信で残る（サーバーに無い 705 を消さず、
    /// サーバーにも端末にも無い 702 の未送信の削除の状態も消さない）。続く Collect の同期がその内容を上げる。
    /// </para>
    /// </remarks>
    private static IEnumerable<SyncModelScenario> RefreshInterruptScenarios()
    {
        foreach (var (point, prelude, write, _, name) in RefreshForceInterruptCells)
        {
            List<ModelWriteOp> setup =
            [
                Folder(SV, 700),
                Item(SV, 701, folder: 700),
                Item(SV, 702, folder: 700),
            ];
            List<ModelOp> ops = [new UpdateItemOp(D1, Direct, 701, 700, null, "c-701", "a-edited")];
            // 洗い替えの後の端末の 702 の内容（題名と blob。null は行が無い）
            (string Title, string Payload)? expected;

            switch (prelude)
            {
                case InterruptPrelude.Update:
                    ops.Add(new UpdateItemOp(D1, Direct, 702, 700, null, "c-702", "b-offline"));
                    expected = ("b-interrupt", "0A0B02BE");
                    break;

                case InterruptPrelude.DeleteRecreate:
                    ops.Add(new DeleteItemOp(D1, Direct, 702));
                    ops.Add(
                        new AddItemOp(D1, Direct, 702, 700, null, "c-702", "again", "0A0B0702")
                    );
                    expected = ("b-interrupt", "0A0B0702");
                    break;

                case InterruptPrelude.Delete:
                    ops.Add(new DeleteItemOp(D1, Direct, 702));
                    expected = ("b-recreated", "0A0B0702");
                    break;

                default:
                    ops.Add(new WritePayloadOp(D1, 702, "DEADBEEF"));
                    expected = ("b-interrupt", "DEADBEEF");
                    break;
            }

            if (write == InterruptWrite.Delete)
            {
                expected = null;
            }

            ModelWriteOp interrupt = write switch
            {
                InterruptWrite.Update => new UpdateItemOp(
                    D1,
                    Direct,
                    702,
                    700,
                    null,
                    "c-702",
                    "b-interrupt"
                ),
                InterruptWrite.Delete => new DeleteItemOp(D1, Direct, 702),
                _ => new AddItemOp(D1, Direct, 702, 700, null, "c-702", "b-recreated", "0A0B0702"),
            };
            ops.Add(new ArmInterruptOp(D1, point, interrupt));
            ops.Add(RefreshAll(D1, force: true));
            // 701 はサーバーの行で置き換わり、702 は端末の内容のまま未送信で残る（捨てた数は実際に捨てた 701 の 1 つだけで、
            // 取得の前に捨てると決めた 702 は数えない）
            ops.Add(Expect.Result(D1).Contains("discarded-changes=1"));
            ops.Add(
                Expect
                    .Rows(D1, ModelTables.Items)
                    .Contains("701 folder=700 * code=c-701 title=t701")
            );
            ops.AddRange(RefreshInterruptAftermath(702, expected));

            yield return new(name, setup, ops);
        }

        foreach (var (point, write, name) in RefreshCleanInterruptCells)
        {
            List<ModelWriteOp> setup =
            [
                Folder(SV, 700),
                Item(SV, 701, folder: 700),
                Item(SV, 702, folder: 700),
            ];
            var (interrupt, key, expected) = write switch
            {
                InterruptCleanWrite.Update => (
                    (ModelWriteOp)
                        new UpdateItemOp(D1, Direct, 702, 700, null, "c-702", "b-interrupt"),
                    702,
                    ((string Title, string Payload)?)("b-interrupt", "0A0B02BE")
                ),
                InterruptCleanWrite.Delete or InterruptCleanWrite.DeleteGoneOnServer => (
                    new DeleteItemOp(D1, Direct, 702),
                    702,
                    null
                ),
                _ => (
                    new AddItemOp(D1, Direct, 705, 700, null, "c-705", "n705", "0A0B0705"),
                    705,
                    ("n705", "0A0B0705")
                ),
            };
            // サーバーの他者が洗い替えの前に 702（子を持たない）を消しておく形：端末の未送信の削除の行は、サーバーにも端末にも
            // 無いが、洗い替えは未送信の行の状態を「両方に無い行」として消さない。続く同期の版つきの削除は、サーバーの書き手が
            // 無い行の削除を何もせずに受けるので、競合なしに送られて片付く
            List<ModelOp> prelude =
                write == InterruptCleanWrite.DeleteGoneOnServer
                    ? [new DeleteItemOp(SV, Direct, 702)]
                    : [];

            yield return new(
                name,
                setup,
                [
                    .. prelude,
                    new ArmInterruptOp(D1, point, interrupt),
                    RefreshAll(D1),
                    Expect.Result(D1).Contains("discarded-changes=0"),
                    .. RefreshInterruptAftermath(key, expected),
                ]
            );
        }
    }

    /// <summary>
    /// 洗い替えの途中の端末の書き込みの行の後段：洗い替えの直後、品目 <paramref name="key"/> が端末の内容（null は行が無い）の
    /// まま未送信で残り、続く Collect の同期がその内容を競合なしに上げて未送信が無くなる
    /// </summary>
    private static IEnumerable<ModelOp> RefreshInterruptAftermath(
        int key,
        (string Title, string Payload)? expected
    )
    {
        yield return Expect
            .Pending(D1)
            .Exact($"{ModelTables.Items} key={key} row={(expected is null ? "gone" : "present")}");

        if (expected is { } local)
        {
            yield return Expect
                .Rows(D1, ModelTables.Items)
                .Contains($"{key} folder=700 * code=c-{key} title={local.Title}");
            yield return new ExpectPayloadOp(D1, key, local.Payload);
        }
        else
        {
            yield return Expect.Rows(D1, ModelTables.Items).Absent($"{key} *");
        }

        yield return Sync(D1);
        yield return Expect.Result(D1).Contains("uploaded=1").Absent("conflict *");
        yield return Expect.Pending(D1).Empty();

        if (expected is { } sent)
        {
            yield return Expect
                .Rows(SV, ModelTables.Items)
                .Contains($"{key} folder=700 * code=c-{key} title={sent.Title}");
            yield return new ExpectPayloadOp(SV, key, sent.Payload);
        }
        else
        {
            yield return Expect.Rows(SV, ModelTables.Items).Absent($"{key} *");
        }
    }

    /// <summary>
    /// 4m-B3・4m-D3・4m-D4: 一意な値の付け替え（更新で空ける・削除で空ける・空いた値を別の行の更新で取る）と、付け替え・
    /// 親の削除・削除伝搬を切った ServerWins の組。効果測定の再現（review-repro-4m）を書き写したもの。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>repro-b3</c>：サーバーでフォルダー 600 を消し、その名前をフォルダー 601 が更新で取る（601 の子 602 も更新）。端末は
    /// 602 と 601 を消してある。ServerWins＋削除伝搬なしの同期は、名前がぶつかって外した親 601（ローカルに無い）と一緒に
    /// 子 602 も保留し、ローカルの外部キーで止まらない（修正 C の前は子だけを戻して毎回止まった）。
    /// </para>
    /// <para>
    /// <c>repro-d3-*</c>：同じ表の別の行の更新が一意な値を空け、先に記録のある行がその値を更新で取る。取る更新はサーバーで
    /// 空く前に送られて UniqueValueTakenOnServer で断られ、空けた更新が届いた後もやり直されない（品目の code とフォルダーの name）。
    /// </para>
    /// <para>
    /// <c>repro-d4-*</c>：消す品目の code を別の品目が取り、同時に別のフォルダーへ付け替え、元のフォルダーを消す。取る更新は
    /// 後回しの段へ回り、元のフォルダーの削除はその付け替えを待たずに送られて DeleteRefusedOnServer で断られ、やり直されない。
    /// </para>
    /// </remarks>
    private static IEnumerable<SyncModelScenario> UniqueValueReassignScenarios()
    {
        // P2-3-N13（乱数の種 13 の形を縮めたもの）：サーバーでフォルダー 772 を別の親へ移し、フォルダー 771 を消して、その名前を
        // 772 が取る。端末のフォルダー 772 はまだ 771 の下にあるので、名前の持ち主 771（サーバーに無い）を、値を取る 772 自身の
        // 古い参照が残す（修正 C の前は、削除伝搬も持ち主の読み直しも 771 を消せず、772 は名前がぶつかって降りなかった）。いまは
        // 772 をサーバーの内容とローカルの名前で先に入れて参照を外し、771 を消してから 772 が名前を取る
        yield return new(
            "n13-holder-referenced-by-taker",
            [
                Folder(SV, 771, name: "h771"),
                Folder(SV, 772, 771, "c772"),
                Folder(SV, 773, name: "q773"),
            ],
            [
                new UpdateFolderOp(SV, Direct, 772, 773, "c772"),
                new DeleteFolderOp(SV, Direct, 771),
                new UpdateFolderOp(SV, Direct, 772, 773, "h771"),
                Sync(D1),
            ]
        );

        // 一意な値の持ち主を、別の表の送るものの無い行が引き留める形
        foreach (var scenario in HolderKeptByOtherRowsScenarios())
        {
            yield return scenario;
        }

        // 乱数の種 14 の形を縮めたもの：サーバーで品目 775・776 の code を（仮の値を挟んで）入れ替え、端末は入れ替える前の値の
        // まま。1 回の同期が打ち切りも競合も残さずに入れ替えを降ろし、端末の 2 行がサーバーと同じ code になる（新しいエンジンの
        // 段の順と適用）。端末の 2 行がまだ相手の値を持つので、1 行ずつ書くと一意制約で断られる形
        yield return new(
            "swap-codes-settles-in-one-sync",
            [Folder(SV, 774), Item(SV, 775, 774, code: "w1"), Item(SV, 776, 774, code: "w2")],
            [
                new UpdateItemOp(SV, Direct, 775, 774, null, "wtmp", "t775"),
                new UpdateItemOp(SV, Direct, 776, 774, null, "w1", "t776"),
                new UpdateItemOp(SV, Direct, 775, 774, null, "w2", "t775"),
                Sync(D1),
                Expect.Result(D1).Absent("truncation *", "conflict *"),
                Expect
                    .Rows(D1, ModelTables.Items)
                    .Contains(
                        "775 folder=774 * code=w2 title=t775",
                        "776 folder=774 * code=w1 title=t776"
                    ),
                Expect.Pending(D1).Empty(),
            ]
        );

        // サーバーで品目 778・779・780 の code を 3 行で回し（778→v2・779→v3・780→v1。途中は仮の値）、端末は回す前の値のまま。
        // 1 回の同期が打ち切りも競合も残さずに回転を降ろし、端末の 3 行がサーバーと同じ code になる（2 行の入れ替えは
        // swap-codes-settles-in-one-sync）
        yield return new(
            "rotate-three-codes-settles-in-one-sync",
            [
                Folder(SV, 777),
                Item(SV, 778, 777, code: "v1"),
                Item(SV, 779, 777, code: "v2"),
                Item(SV, 780, 777, code: "v3"),
            ],
            [
                new UpdateItemOp(SV, Direct, 778, 777, null, "vtmp", "t778"),
                new UpdateItemOp(SV, Direct, 780, 777, null, "v1", "t780"),
                new UpdateItemOp(SV, Direct, 779, 777, null, "v3", "t779"),
                new UpdateItemOp(SV, Direct, 778, 777, null, "v2", "t778"),
                Sync(D1),
                Expect.Result(D1).Absent("truncation *", "conflict *"),
                Expect
                    .Rows(D1, ModelTables.Items)
                    .Contains(
                        "778 folder=777 * code=v2 title=t778",
                        "779 folder=777 * code=v3 title=t779",
                        "780 folder=777 * code=v1 title=t780"
                    ),
                Expect.Pending(D1).Empty(),
            ]
        );

        // 乱数の夜間の種 786 の形を縮めたもの：端末 2 がフォルダー 781 の下に品目を足す。端末 1 がフォルダー 781 を消して上げる。
        // 端末 2 の後勝ち＋ServerWins の同期は、親の無い品目の追加を捨ててローカルから消し（DiscardedByServerWins として
        // 実行が変えた行の一覧に載る）、その後の blob のコピーで例外になる。次の同期（削除伝搬なし）は、消した品目を送らずに終わる
        yield return new(
            "n786-thrown-serverwins-removal-then-record-dropped",
            [Folder(SV, 781), Folder(SV, 782), Item(SV, 783, 782)],
            [
                Item(D2, 784, 781),
                new DeleteFolderOp(D1, Direct, 781),
                Sync(D1),
                new WritePayloadOp(SV, 783, "0F0F0F0F"),
                new ArmFaultOp(D2, ModelFaultKind.BlobDownload),
                Sync(D2, SyncMode.LastWriteWins, SyncConflictPolicy.ServerWins),
                new ExpectLocalOp(D2, ModelTables.Items, "784", null),
                new ExpectLocalRowChangeOp(
                    D2,
                    ModelTables.Items,
                    "784",
                    SyncLocalRowChangeReason.DiscardedByServerWins
                ),
                Sync(
                    D2,
                    SyncMode.LastWriteWins,
                    SyncConflictPolicy.ServerWins,
                    propagateDeletes: false
                ),
            ]
        );

        // 4m-D2 の upsert の形（夜間の種 667 を縮めたもの）：取る側の記録が先の付け替え（4m-D3 の形）で、取る更新にサーバーへの
        // 書き込みの一時的な失敗が当たる。持ち主がまだ値を持つので UniqueValueTakenOnServer と判定し、後勝ち＋ServerWins は
        // 決着させて利用者の更新を捨てる（届かない）。一時的な失敗をサーバーが断った理由と取り違える根は 4m-D2 の削除と同じ
        yield return new(
            "repro-d2-upsert-unique-lww-serverwins",
            [Folder(SV, 791, name: "a791"), Folder(SV, 792, name: "b792")],
            [
                new UpdateFolderOp(D1, Direct, 792, null, "b792"),
                new UpdateFolderOp(D1, Direct, 791, null, "y791"),
                new UpdateFolderOp(D1, Direct, 792, null, "a791"),
                new ArmFaultOp(D1, ModelFaultKind.ServerWrite),
                Sync(D1, SyncMode.LastWriteWins, SyncConflictPolicy.ServerWins),
                Sync(D1),
                new ExpectLocalOp(SV, ModelTables.Folders, "792", "parent=null name=a791"),
            ]
        );

        // 同じ形を後勝ち＋LocalWins で（夜間の種 958）。決着させずに根拠の無い UniqueValueTakenOnServer を報告する（次の同期で届く）
        yield return new(
            "repro-d2-upsert-unique-lww-localwins",
            [Folder(SV, 795, name: "a795"), Folder(SV, 796, name: "b796")],
            [
                new UpdateFolderOp(D1, Direct, 796, null, "b796"),
                new UpdateFolderOp(D1, Direct, 795, null, "y795"),
                new UpdateFolderOp(D1, Direct, 796, null, "a795"),
                new ArmFaultOp(D1, ModelFaultKind.ServerWrite),
                Sync(D1, SyncMode.LastWriteWins, SyncConflictPolicy.LocalWins),
                Sync(D1),
                new ExpectLocalOp(SV, ModelTables.Folders, "796", "parent=null name=a795"),
            ]
        );

        // 値を手放す持ち主の書き込み自身がサーバーに断られた形（種 4288 を縮めたもの）。サーバーの他者が 798 で x798 を取り、
        // 797 を消す。端末は 799 で x798 を取りに行き（c799 を手放す）、サーバーに無い 797 で c799 を取る。後勝ち＋ServerWins・
        // 削除伝搬なしの同期で両方が断られ、797 は決着する（サーバーの 799 が c799 を持つ＝根拠がある）。799 のサーバーの行は
        // ローカルの 797 が c799 を持ち消せないので戻せず、記録が残り報告されない（docs の「競合」の節：ServerWins が戻せなかった行は変更を残し、決定を後の実行へ持ち越す）。
        // 判定役は、手放しが同じ実行で届くはずとみなして持ち主 799 を割り引かない（手放し自身にサーバーで断られる根拠がある）
        yield return new(
            "repro-d2-upsert-unique-lww-serverwins-held-holder-is-basis",
            [
                Folder(SV, 797, name: "a797"),
                Folder(SV, 798, name: "b798"),
                Folder(SV, 799, name: "c799"),
            ],
            [
                new UpdateFolderOp(SV, Direct, 798, null, "x798"),
                new DeleteFolderOp(SV, Direct, 797),
                new UpdateFolderOp(D1, Direct, 799, null, "x798"),
                new UpdateFolderOp(D1, Direct, 797, null, "c799"),
                Sync(
                    D1,
                    SyncMode.LastWriteWins,
                    SyncConflictPolicy.ServerWins,
                    propagateDeletes: false
                ),
                Expect.Result(D1).Absent("conflict *"),
                new ExpectLocalRowChangeOp(
                    D1,
                    ModelTables.Folders,
                    "797",
                    SyncLocalRowChangeReason.DiscardedByServerWins
                ),
                Expect.Pending(D1).Exact($"{ModelTables.Folders} key=799 row=present"),
            ]
        );

        // P2-3-N14（夜間の種 132・146 を縮めたもの）：サーバーでフォルダー 803 が名前を手放し、802 がその名前を取り、その後 803 を
        // 新しく作ったフォルダー 804 の下へ移す。端末のダウンロードは 802 の適用が一意な名前でぶつかり、持ち主 803 を読み直す
        // （親の 804 も読み直して先に入れる）。読み直しの後のやり直しは、最初の試行で挿入と決めた 804 を、ローカルにある行として
        // 更新に決め直さなければならない（修正 C の前は MarkUpdated が挿入の印を残し、804 をもう一度挿入して一意制約の例外で止まった）
        yield return new(
            "n14-holder-moved-under-new-parent-in-batch",
            [
                Folder(SV, 801, name: "p801"),
                Folder(SV, 802, 801, "f802"),
                Folder(SV, 803, name: "f803"),
            ],
            [
                new UpdateFolderOp(SV, Direct, 803, null, "f805"),
                new UpdateFolderOp(SV, Direct, 802, 801, "f803"),
                Folder(SV, 804),
                new UpdateFolderOp(SV, Direct, 803, 804, "f806"),
                Sync(D2),
            ]
        );

        // N14 の対照：持ち主の移り先が初めからあるフォルダーなら、読み直しとやり直しで通る
        yield return new(
            "n14-control-holder-moved-under-existing-parent",
            [
                Folder(SV, 811, name: "p811"),
                Folder(SV, 812, 811, "f812"),
                Folder(SV, 813, name: "f813"),
                Folder(SV, 814),
            ],
            [
                new UpdateFolderOp(SV, Direct, 813, null, "f815"),
                new UpdateFolderOp(SV, Direct, 812, 811, "f813"),
                new UpdateFolderOp(SV, Direct, 813, 814, "f816"),
                Sync(D2),
            ]
        );

        // フォルダーの name で swap-codes-settles-in-one-sync と同じ形（夜間の種 255）：サーバーで 831・832 の name を入れ替え、
        // 1 回の同期が打ち切りも競合も残さずに降ろす（自己参照の外部キーを持つ表の入れ替え）
        yield return new(
            "swap-folder-names-settles-in-one-sync",
            [Folder(SV, 831, name: "w831"), Folder(SV, 832, name: "w832")],
            [
                new UpdateFolderOp(SV, Direct, 831, null, "wtmp831"),
                new UpdateFolderOp(SV, Direct, 832, null, "w831"),
                new UpdateFolderOp(SV, Direct, 831, null, "w832"),
                Sync(D1),
                Expect.Result(D1).Absent("truncation *", "conflict *"),
                Expect
                    .Rows(D1, ModelTables.Folders)
                    .Contains("831 parent=null name=w832", "832 parent=null name=w831"),
                Expect.Pending(D1).Empty(),
            ]
        );

        // P2-3-N15（夜間の種 366・331 を縮めたもの）：端末で 2 つのフォルダーの名前を（仮の名前を挟んで）入れ替えた。上げる記録は
        // 行ごとの最後の値なので、どちらの更新もサーバーで相手が持つ名前とぶつかって UniqueValueTakenOnServer で断られ、
        // ServerWins の読み直しもローカルの相手とぶつかって戻せない（静止化しない）。3 行以上の循環も同じ形（種 331 は品目の 3 行）
        yield return new(
            "n15-pending-unique-cycle",
            [Folder(SV, 841, name: "v841"), Folder(SV, 842, name: "v842")],
            [
                new UpdateFolderOp(D1, Direct, 841, null, "vtmp841"),
                new UpdateFolderOp(D1, Direct, 842, null, "v841"),
                new UpdateFolderOp(D1, Direct, 841, null, "v842"),
                Sync(D1),
            ]
        );

        // N15 の 3 行の循環（品目の code・夜間の種 331 の形）：端末で 846→847→848→846 の順に code を回す
        yield return new(
            "n15-pending-unique-cycle-three-items",
            [
                Folder(SV, 845),
                Item(SV, 846, 845, code: "r846"),
                Item(SV, 847, 845, code: "r847"),
                Item(SV, 848, 845, code: "r848"),
            ],
            [
                new UpdateItemOp(D1, Direct, 846, 845, null, "rtmp", "t846"),
                new UpdateItemOp(D1, Direct, 848, 845, null, "r846", "t848"),
                new UpdateItemOp(D1, Direct, 847, 845, null, "r848", "t847"),
                new UpdateItemOp(D1, Direct, 846, 845, null, "r847", "t846"),
                Sync(D1),
            ]
        );
        // ServerWins の読み直しは、ぶつかって外した親（ローカルに無い）の子を戻さず、親と一緒に保留する（修正 C の前は子だけを
        // 戻してローカルの外部キーで毎回止まった）
        yield return new(
            "repro-b3",
            [
                Folder(SV, 600, name: "h600"),
                Folder(SV, 601, name: "p601"),
                Folder(SV, 602, 601, "c602"),
            ],
            [
                new DeleteFolderOp(D1, Direct, 602),
                new DeleteFolderOp(D1, Direct, 601),
                new DeleteFolderOp(SV, Direct, 600),
                new UpdateFolderOp(SV, Direct, 601, null, "h600"),
                new UpdateFolderOp(SV, Direct, 602, 601, "c602x"),
                Sync(D1, policy: SyncConflictPolicy.ServerWins, propagateDeletes: false),
                Sync(D1, policy: SyncConflictPolicy.ServerWins, propagateDeletes: false),
            ]
        );

        // repro-b3 の 3 段：外した親 651（ローカルに無い）の子 652 もローカルに無いので、その子 653 も一緒に保留する（推移）
        yield return new(
            "repro-b3-grandchild",
            [
                Folder(SV, 650, name: "h650"),
                Folder(SV, 651, name: "p651"),
                Folder(SV, 652, 651, "c652"),
                Folder(SV, 653, 652, "g653"),
            ],
            [
                new DeleteFolderOp(D1, Direct, 653),
                new DeleteFolderOp(D1, Direct, 652),
                new DeleteFolderOp(D1, Direct, 651),
                new DeleteFolderOp(SV, Direct, 650),
                new UpdateFolderOp(SV, Direct, 651, null, "h650"),
                new UpdateFolderOp(SV, Direct, 652, 651, "c652x"),
                new UpdateFolderOp(SV, Direct, 653, 652, "g653x"),
                Sync(D1, policy: SyncConflictPolicy.ServerWins, propagateDeletes: false),
                Sync(D1, policy: SyncConflictPolicy.ServerWins, propagateDeletes: false),
            ]
        );

        // 対照：外した親 656 がローカルにあれば、その下の子 657 と孫 658 は戻す（ローカルで消した孫 658 が 1 回目の同期で戻る）
        yield return new(
            "repro-b3-grandchild-under-present-child",
            [
                Folder(SV, 655, name: "h655"),
                Folder(SV, 656, name: "p656"),
                Folder(SV, 657, 656, "c657"),
                Folder(SV, 658, 657, "g658"),
            ],
            [
                new DeleteFolderOp(D1, Direct, 658),
                new UpdateFolderOp(D1, Direct, 657, 656, "c657d"),
                new UpdateFolderOp(D1, Direct, 656, null, "p656d"),
                new DeleteFolderOp(SV, Direct, 655),
                new UpdateFolderOp(SV, Direct, 656, null, "h655"),
                new UpdateFolderOp(SV, Direct, 657, 656, "c657x"),
                new UpdateFolderOp(SV, Direct, 658, 657, "g658x"),
                Sync(D1, policy: SyncConflictPolicy.ServerWins, propagateDeletes: false),
                new ExpectLocalOp(D1, ModelTables.Folders, "657", "parent=656 name=c657x"),
                new ExpectLocalOp(D1, ModelTables.Folders, "658", "parent=657 name=g658x"),
            ]
        );

        // 夜間の種 1119 を縮めたもの（B3 を直すと見えた形）：サーバーでフォルダー 862 を 861 の下へ移し、861 の名前を、端末が 862 に
        // 付けた名前 x にする。端末は 861 を消し、862 の名前を x にしてある。ServerWins の読み直しは、861 を戻すと名前 x がローカルの
        // 862 とぶつかり、862 を持ち主として読み直すと新しい親 861 がローカルに無い（循環。修正 C の前はどちらも戻せず、記録が
        // 残って静止化しなかった）。いまは 862 が一意な値だけを先に手放し、861・862 の順に入る
        yield return new(
            "serverwins-holder-moves-under-taker",
            [Folder(SV, 860), Folder(SV, 861, name: "n861"), Folder(SV, 862, 860, "n862")],
            [
                new DeleteFolderOp(D1, Direct, 861),
                new UpdateFolderOp(D1, Direct, 862, 860, "x"),
                new UpdateFolderOp(SV, Direct, 862, 861, "z862"),
                new UpdateFolderOp(SV, Direct, 861, null, "x"),
                Sync(D1, policy: SyncConflictPolicy.ServerWins),
            ]
        );

        // 夜間の種 734 を縮めたもの（N17 の持ち主が 2 段に連なる形・ダウンロードの経路）：端末はフォルダー 872 を 871 の下へ移し、
        // 872 の元の親 870 を消してある。サーバーでは 872 の名前を z872 に、871 の名前を 872 の古い名前に、870 の名前を 871 の古い
        // 名前にする（872 の親は 870 のまま）。ServerWins のダウンロードは、872 の親 870 を戻そうとして名前が 871 とぶつかり、871 を
        // 新しくしようとして名前が 872 とぶつかり、872 は親 870 がまだローカルに無いので戻せない（3 つの循環）。872 が一意な値だけを
        // 先に手放す（親は 871 のまま）と、871・870・872 の順に入る
        yield return new(
            "serverwins-holder-chain-moves-under-taker",
            [
                Folder(SV, 870, name: "n870"),
                Folder(SV, 871, name: "n871"),
                Folder(SV, 872, 870, "n872"),
            ],
            [
                new UpdateFolderOp(D1, Direct, 872, 871, "n872"),
                new DeleteFolderOp(D1, Direct, 870),
                new UpdateFolderOp(SV, Direct, 872, 870, "z872"),
                new UpdateFolderOp(SV, Direct, 871, null, "n872"),
                new UpdateFolderOp(SV, Direct, 870, null, "n871"),
                Sync(D1, policy: SyncConflictPolicy.ServerWins),
                new ExpectLocalOp(D1, ModelTables.Folders, "870", "parent=null name=n871"),
                new ExpectLocalOp(D1, ModelTables.Folders, "871", "parent=null name=n872"),
                new ExpectLocalOp(D1, ModelTables.Folders, "872", "parent=870 name=z872"),
            ]
        );

        // 対照（持ち主が別の理由で保留される形）：サーバーでフォルダー 881 の名前を y881 に変え、その古い名前 x881 をフォルダー 882
        // が取り、続けて 881 を 880 の下へ移す。端末は 880 を消してあり、その削除はサーバーに断られて（881 が参照する）未送信の
        // まま残る。ダウンロードは 882 が名前 x881 でローカルの 881 とぶつかり、881 を新しくしようとすると親 880 が未送信の削除で
        // 保留になる。保留の理由が読み直しの途中の行でないので、881 は一意な値を手放さない（手放すと、名前だけがサーバーの値で
        // 親は古いままの行が残る）。ダウンロードは 882 で止まり、881 も 882 も元のまま
        yield return new(
            "holder-held-for-another-reason-keeps-its-values",
            [
                Folder(SV, 880, name: "p880"),
                Folder(SV, 881, name: "x881"),
                Folder(SV, 882, name: "q882"),
            ],
            [
                new DeleteFolderOp(D1, Direct, 880),
                new UpdateFolderOp(SV, Direct, 881, null, "y881"),
                new UpdateFolderOp(SV, Direct, 882, null, "x881"),
                new UpdateFolderOp(SV, Direct, 881, 880, "y881"),
                Sync(D1),
                new ExpectLocalOp(D1, ModelTables.Folders, "881", "parent=null name=x881"),
                new ExpectLocalOp(D1, ModelTables.Folders, "882", "parent=null name=q882"),
            ]
        );

        foreach (
            var (name, mode, policy) in new (string, SyncMode, SyncConflictPolicy)[]
            {
                ("versioned-collect", SyncMode.Versioned, SyncConflictPolicy.Collect),
                ("lww-serverwins", SyncMode.LastWriteWins, SyncConflictPolicy.ServerWins),
            }
        )
        {
            yield return new(
                $"repro-d3-{name}",
                [Folder(SV, 700), Item(SV, 701, 700, code: "x"), Item(SV, 702, 700, code: "b")],
                [
                    new UpdateItemOp(D1, Direct, 702, 700, null, "b", "edited"),
                    new UpdateItemOp(D1, Direct, 701, 700, null, "y", "t701"),
                    new UpdateItemOp(D1, Direct, 702, 700, null, "x", "edited"),
                    Sync(D1, mode, policy),
                    new ExpectLocalOp(
                        SV,
                        ModelTables.Items,
                        "702",
                        "folder=700 label=null code=x title=edited"
                    ),
                    new ExpectLocalOp(
                        SV,
                        ModelTables.Items,
                        "701",
                        "folder=700 label=null code=y title=t701"
                    ),
                    Sync(D1),
                    new ExpectLocalOp(
                        SV,
                        ModelTables.Items,
                        "702",
                        "folder=700 label=null code=x title=edited"
                    ),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Items,
                        "702",
                        "folder=700 label=null code=x title=edited"
                    ),
                ]
            );

            // 同じ形をフォルダーの name で（自己参照の表）。取る側は親の付け替えで先に記録を持つ
            yield return new(
                $"repro-d3-folder-name-{name}",
                [Folder(SV, 760, name: "x"), Folder(SV, 761, name: "b"), Folder(SV, 763)],
                [
                    new UpdateFolderOp(D1, Direct, 761, 763, "b"),
                    new UpdateFolderOp(D1, Direct, 760, null, "y"),
                    new UpdateFolderOp(D1, Direct, 761, 763, "x"),
                    Sync(D1, mode, policy),
                    new ExpectLocalOp(SV, ModelTables.Folders, "761", "parent=763 name=x"),
                    new ExpectLocalOp(SV, ModelTables.Folders, "760", "parent=null name=y"),
                    Sync(D1),
                    new ExpectLocalOp(SV, ModelTables.Folders, "761", "parent=763 name=x"),
                    new ExpectLocalOp(D1, ModelTables.Folders, "761", "parent=763 name=x"),
                ]
            );

            yield return new(
                $"repro-d4-{name}",
                [
                    Folder(SV, 710),
                    Folder(SV, 712),
                    Item(SV, 711, 710, code: "c1"),
                    Item(SV, 713, 710, code: "k"),
                ],
                [
                    new DeleteItemOp(D1, Direct, 713),
                    new UpdateItemOp(D1, Direct, 711, 712, null, "k", "t711"),
                    new DeleteFolderOp(D1, Direct, 710),
                    Sync(D1, mode, policy),
                    new ExpectLocalOp(SV, ModelTables.Folders, "710", null),
                    new ExpectLocalOp(D1, ModelTables.Folders, "710", null),
                    Sync(D1),
                    new ExpectLocalOp(SV, ModelTables.Folders, "710", null),
                    new ExpectLocalOp(D1, ModelTables.Folders, "710", null),
                ]
            );
        }
    }

    /// <summary>
    /// 4m-D2: サーバーへの書き込みの一時的な失敗の後で、利用者の意図が届くか（参照される表＝フォルダーの更新・削除）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>repro-d2-*</c>（期待の手を持たない＝オラクルだけが見る形）：参照する行の無いフォルダーの削除が一時的な失敗で
    /// 落ちる。エンジンは「参照する表がある」ことだけで DeleteRefusedOnServer と判定する。根拠の確認（サーバーに参照する行が
    /// 無い）が <c>3/spurious:…:after-fault</c> で名指しする。
    /// </para>
    /// <para>
    /// <c>reach-after-fault-*</c>：操作（更新・削除）×（Versioned＋Collect・Versioned＋LocalWins・後勝ち＋Collect・
    /// 後勝ち＋LocalWins・後勝ち＋ServerWins）。失敗を仕掛けた同期の後、失敗の無い同期でサーバーに利用者の意図が届く
    /// （Versioned＋ServerWins は端末の変更を捨てる操作なので入れない）。
    /// </para>
    /// </remarks>
    private static IEnumerable<SyncModelScenario> TransientFaultScenarios()
    {
        foreach (
            var (name, mode, policy) in new (string, SyncMode, SyncConflictPolicy)[]
            {
                ("versioned-collect", SyncMode.Versioned, SyncConflictPolicy.Collect),
                ("lww-serverwins", SyncMode.LastWriteWins, SyncConflictPolicy.ServerWins),
            }
        )
        {
            yield return new(
                $"repro-d2-{name}",
                [Folder(SV, 720)],
                [
                    new DeleteFolderOp(D1, Direct, 720),
                    new ArmFaultOp(D1, ModelFaultKind.ServerWrite),
                    Sync(D1, mode, policy),
                    Sync(D1),
                ]
            );
        }

        // 対照：サーバーに参照する行（品目 726）が本当にあれば、削除は DeleteRefusedOnServer のまま（参照の確認がサーバーの子の
        // 表の行を読んで見つける）。失敗を仕掛けない行は SQL Server の転送でも流れる。仕掛けた行は、一時的な失敗が当たっても
        // 参照があれば断られたと報告する
        foreach (var (name, fault) in new[] { ("", false), ("-after-fault", true) })
        {
            yield return new(
                $"d2-delete-refused-by-referencing-row{name}",
                [Folder(SV, 725)],
                [
                    new DeleteFolderOp(D1, Direct, 725),
                    Item(SV, 726, 725),
                    .. fault
                        ? [new ArmFaultOp(D1, ModelFaultKind.ServerWrite)]
                        : Array.Empty<ModelOp>(),
                    Sync(D1),
                    new ExpectLocalOp(SV, ModelTables.Folders, "725", "parent=null name=f725"),
                ]
            );
        }

        // 確認そのものの失敗：参照する行の無い削除に、サーバーへの書き込みの失敗と、取得の失敗（参照する行の確認の読み取りで
        // 当たる）の両方を仕掛ける。確認が失敗したら、元の失敗と確認の失敗をまとめた AggregateException を投げ、記録を残す
        // （後勝ち＋ServerWins でも競合にせず、削除を捨てない）。次の同期で削除が通る
        yield return new(
            "d2-delete-check-fails-lww-serverwins",
            [Folder(SV, 728)],
            [
                new DeleteFolderOp(D1, Direct, 728),
                new ArmFaultOp(D1, ModelFaultKind.ServerWrite),
                new ArmFaultOp(D1, ModelFaultKind.ServerFetch),
                Sync(D1, SyncMode.LastWriteWins, SyncConflictPolicy.ServerWins),
                new ExpectLocalOp(D1, ModelTables.Folders, "728", null),
                Sync(D1),
                new ExpectLocalOp(SV, ModelTables.Folders, "728", null),
            ]
        );

        var cases = new (string Name, SyncMode Mode, SyncConflictPolicy Policy)[]
        {
            ("versioned-collect", SyncMode.Versioned, SyncConflictPolicy.Collect),
            ("versioned-localwins", SyncMode.Versioned, SyncConflictPolicy.LocalWins),
            ("lww-collect", SyncMode.LastWriteWins, SyncConflictPolicy.Collect),
            ("lww-localwins", SyncMode.LastWriteWins, SyncConflictPolicy.LocalWins),
            ("lww-serverwins", SyncMode.LastWriteWins, SyncConflictPolicy.ServerWins),
        };
        var index = 0;

        foreach (var (name, mode, policy) in cases)
        {
            var updated = 740 + (2 * index);
            var deleted = updated + 1;
            index++;

            yield return new(
                $"reach-after-fault-update-{name}",
                [Folder(SV, updated)],
                [
                    new UpdateFolderOp(D1, Direct, updated, null, "d1"),
                    new ArmFaultOp(D1, ModelFaultKind.ServerWrite),
                    Sync(D1, mode, policy),
                    Sync(D1),
                    new ExpectLocalOp(
                        SV,
                        ModelTables.Folders,
                        ModelDbState.Key(updated),
                        "parent=null name=d1"
                    ),
                ]
            );

            yield return new(
                $"reach-after-fault-delete-{name}",
                [Folder(SV, deleted)],
                [
                    new DeleteFolderOp(D1, Direct, deleted),
                    new ArmFaultOp(D1, ModelFaultKind.ServerWrite),
                    Sync(D1, mode, policy),
                    Sync(D1),
                    new ExpectLocalOp(SV, ModelTables.Folders, ModelDbState.Key(deleted), null),
                ]
            );
        }
    }

    /// <summary>
    /// 書き手が 2 人のキーの期待値（ポリシー×ぶつかり方）。端末 1 が先に（Collect で）上げ、端末 2 が古い版のまま書いて、
    /// 調べるポリシーで上げる。
    /// </summary>
    /// <remarks>
    /// ServerWins は端末 2 の変更を送らずに捨ててサーバーの行で上書きする＝端末 1 の値が残る。Collect は競合を報告して
    /// 残すだけなので、最後の静止化（Collect → ServerWins）が決着させる＝ServerWins と同じ期待になる。LocalWins は端末 2 の
    /// 変更を強制して送る（削除された行は復活させ、編集された行は消す）。後勝ち（LastWriteWins）はポリシーを見ず、後から
    /// 上げた端末 2 が勝つ。
    /// </remarks>
    private static IEnumerable<SyncModelScenario> PolicyScenarios()
    {
        var cases = new (string Name, SyncMode Mode, SyncConflictPolicy Policy)[]
        {
            ("collect", SyncMode.Versioned, SyncConflictPolicy.Collect),
            ("serverwins", SyncMode.Versioned, SyncConflictPolicy.ServerWins),
            ("localwins", SyncMode.Versioned, SyncConflictPolicy.LocalWins),
            ("lww", SyncMode.LastWriteWins, SyncConflictPolicy.Collect),
        };

        foreach (var (name, mode, policy) in cases)
        {
            var deviceTwoWins =
                policy == SyncConflictPolicy.LocalWins || mode == SyncMode.LastWriteWins;

            // 編集×編集: 端末 1 の編集が先に届き、端末 2 の編集がぶつかる
            yield return new(
                $"policy-{name}-edit-edit",
                [Folder(SV, 200, name: "base")],
                [
                    new UpdateFolderOp(D1, Direct, 200, null, "d1"),
                    Sync(D1, mode),
                    new UpdateFolderOp(D2, Direct, 200, null, "d2"),
                    Sync(D2, mode, policy),
                ],
                state => ExpectFolder(state, 200, deviceTwoWins ? "d2" : "d1")
            );

            // 削除×編集: 端末 1 の削除が先に届き、端末 2 の編集がぶつかる（端末 2 が勝てば行が復活する）
            yield return new(
                $"policy-{name}-delete-edit",
                [Folder(SV, 201, name: "base")],
                [
                    new DeleteFolderOp(D1, Direct, 201),
                    Sync(D1, mode),
                    new UpdateFolderOp(D2, Direct, 201, null, "d2"),
                    Sync(D2, mode, policy),
                ],
                state => ExpectFolder(state, 201, deviceTwoWins ? "d2" : null)
            );

            // 編集×削除: 端末 1 の編集が先に届き、端末 2 の削除がぶつかる（端末 2 が勝てば行が消える）
            yield return new(
                $"policy-{name}-edit-delete",
                [Folder(SV, 202, name: "base")],
                [
                    new UpdateFolderOp(D1, Direct, 202, null, "d1"),
                    Sync(D1, mode),
                    new DeleteFolderOp(D2, Direct, 202),
                    Sync(D2, mode, policy),
                ],
                state => ExpectFolder(state, 202, deviceTwoWins ? null : "d1")
            );
        }
    }

    /// <summary>
    /// N7: 端末 2 が先に取った code を、端末 1 がオフラインで作った行が使う（ポリシー 3 つ × モード 2 つ）。
    /// </summary>
    /// <remarks>
    /// Collect と LocalWins は UniqueValueTakenOnServer で報告して記録を残す（端末 1 の行は残り、サーバーには上がらず、
    /// 端末 2 の行はぶつかるのでそのランでは降りない）。ServerWins はどちらのモードでも決着させる（端末 1 の新しい行は
    /// 捨てられて消え、端末 2 の行が降りる）。
    /// </remarks>
    private static IEnumerable<SyncModelScenario> UniqueValueTakenScenarios()
    {
        var cases = new (string Name, SyncMode Mode, SyncConflictPolicy Policy)[]
        {
            ("collect", SyncMode.Versioned, SyncConflictPolicy.Collect),
            ("serverwins", SyncMode.Versioned, SyncConflictPolicy.ServerWins),
            ("localwins", SyncMode.Versioned, SyncConflictPolicy.LocalWins),
            ("lww-collect", SyncMode.LastWriteWins, SyncConflictPolicy.Collect),
            ("lww-serverwins", SyncMode.LastWriteWins, SyncConflictPolicy.ServerWins),
            ("lww-localwins", SyncMode.LastWriteWins, SyncConflictPolicy.LocalWins),
        };
        var index = 0;

        foreach (var (name, mode, policy) in cases)
        {
            var folder = 350 + (10 * index);
            var taken = folder + 1;
            var mine = folder + 2;
            var code = $"z{index}";
            var serverWins = policy == SyncConflictPolicy.ServerWins;
            index++;

            yield return new(
                $"n7-{name}",
                [Folder(SV, folder)],
                [
                    Item(D2, taken, folder: folder, code: code),
                    Sync(D2),
                    Item(D1, mine, folder: folder, code: code),
                    Sync(D1, mode, policy),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Items,
                        ModelDbState.Key(mine),
                        serverWins ? null : $"folder={folder} label=null code={code} title=t{mine}"
                    ),
                    new ExpectLocalOp(
                        D1,
                        ModelTables.Items,
                        ModelDbState.Key(taken),
                        serverWins ? $"folder={folder} label=null code={code} title=t{taken}" : null
                    ),
                    new ExpectLocalOp(SV, ModelTables.Items, ModelDbState.Key(mine), null),
                ]
            );
        }
    }

    /// <summary>
    /// 一意な値の別表記（大文字小文字だけの違い〔ASCII・非 ASCII〕・末尾の空白だけの違い）：端末 2 が上げた品目の code の別表記で、
    /// 端末 1 が別の品目を作って同期する（n7-* の値を別表記にした形）。サーバーが同じ値とみなすか（SQLite は序数・SQL Server
    /// は大文字小文字と末尾の空白を区別しない）で期待が分かれる：同じなら UniqueValueTakenOnServer で断られ、Collect と
    /// LocalWins は報告し続け（記録とローカルの行が残る）、その後の ServerWins の同期が変更を捨てて揃える。後勝ち＋ServerWins は
    /// その同期で捨てる。別なら普通に上がる。Versioned＋ServerWins はサーバーへ書かずに捨てるので、照合順序に依らない（行に
    /// しない）。
    /// </summary>
    private static IEnumerable<SyncModelScenario> UniqueSpellingScenarios()
    {
        var spellings = new (string Name, string Held, string Spelled)[]
        {
            ("ascii-case", "abc", "ABC"),
            ("non-ascii-case", "éж", "ÉЖ"),
            ("trailing-space", "tsp", "tsp "),
        };
        var cases = new (string Name, SyncMode Mode, SyncConflictPolicy Policy)[]
        {
            ("collect", SyncMode.Versioned, SyncConflictPolicy.Collect),
            ("localwins", SyncMode.Versioned, SyncConflictPolicy.LocalWins),
            ("lww-serverwins", SyncMode.LastWriteWins, SyncConflictPolicy.ServerWins),
        };
        var index = 0;

        foreach (var (spelling, held, spelled) in spellings)
        {
            foreach (var (name, mode, policy) in cases)
            {
                var folder = 4000 + (10 * index);
                var taken = folder + 1;
                var mine = folder + 2;
                var heldCode = $"{held}{index}";
                var spelledCode = $"{spelled[..held.Length]}{index}{spelled[held.Length..]}";
                var serverWins = policy == SyncConflictPolicy.ServerWins;
                var mineRow = $"folder={folder} label=null code={spelledCode} title=t{mine}";
                var takenRow = $"folder={folder} label=null code={heldCode} title=t{taken}";
                var conflict =
                    $"conflict {ModelTables.Items} key={ModelDbState.Key(mine)} op=Upsert reason=UniqueValueTakenOnServer *";
                index++;

                // ServerWins が変更を捨てた後：取った品目だけが残り、サーバーにも自分の品目は無い
                ModelOp[] settled =
                [
                    new ExpectLocalOp(D1, ModelTables.Items, ModelDbState.Key(mine), null),
                    new ExpectLocalOp(D1, ModelTables.Items, ModelDbState.Key(taken), takenRow),
                    new ExpectLocalOp(SV, ModelTables.Items, ModelDbState.Key(mine), null),
                ];

                // サーバーが同じ値とみなす：断られる。後勝ち＋ServerWins はその同期で捨て、ほかは報告し続けてから ServerWins で揃える
                IReadOnlyList<ModelOp> same = serverWins
                    ? [Expect.Result(D1).Absent("conflict *"), .. settled]
                    :
                    [
                        Expect.Result(D1).Single(conflict),
                        new ExpectLocalOp(D1, ModelTables.Items, ModelDbState.Key(mine), mineRow),
                        new ExpectLocalOp(SV, ModelTables.Items, ModelDbState.Key(mine), null),
                        // 報告し続ける（次の同期でも同じ競合で、行は残る）
                        Sync(D1, mode, policy),
                        Expect.Result(D1).Single(conflict),
                        new ExpectLocalOp(D1, ModelTables.Items, ModelDbState.Key(mine), mineRow),
                        Sync(D1, SyncMode.Versioned, SyncConflictPolicy.ServerWins),
                        .. settled,
                    ];

                // サーバーが別の値とみなす：普通に上がる
                IReadOnlyList<ModelOp> different =
                [
                    Expect.Result(D1).Absent("conflict *"),
                    new ExpectLocalOp(SV, ModelTables.Items, ModelDbState.Key(mine), mineRow),
                ];

                yield return new(
                    $"n7s-{spelling}-{name}",
                    [Folder(SV, folder)],
                    [
                        Item(D2, taken, folder: folder, code: heldCode),
                        Sync(D2),
                        Item(D1, mine, folder: folder, code: spelledCode),
                        Sync(D1, mode, policy),
                        new WhenServerSameUniqueOp(heldCode, spelledCode, same, different),
                    ]
                );
            }
        }
    }

    private static string? ExpectFolder(ModelDbState state, int id, string? name)
    {
        var actual = state.Folders.TryGetValue(id, out var row) ? row.Name : null;

        return actual == name
            ? null
            : $"folder {id}: expected {name ?? "(deleted)"}, got {actual ?? "(deleted)"}";
    }
}
