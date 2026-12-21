using System;
using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.GeneratedSyncModelFixture;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 同期のモデルの乱数の操作の列の次元表・網羅しない組の一覧・台帳の行
/// </summary>
/// <remarks>
/// <para>
/// ケースは、乱数の種の 1 歩で <see cref="SyncModelGenerator.Next"/> が返した操作 1 つ。観測は生成器が返した値
/// （操作の記録と、生成器がコンストラクタで決めた <see cref="SyncModelGenerator.Mode"/> などのプロパティ）を読むだけで、
/// 乱数を引かない（種の指紋は変わらない）。操作は実行の前に観測する（同じ歩の前の操作が失敗して実行されなかった操作も数える）。
/// </para>
/// <para>
/// 網羅しない組の照合は、直結・新しいエンジンの端末の乱数の種を既定の数で流したときだけ行う（範囲 <see cref="EngineScope"/>）。
/// HTTP・SQL Server の派生は種の数が少なく（既定 10）、SQL Server は失敗の注入の組を流さないので、観測と要約だけにする
/// （転送経路は、後の区切りで行列の軸として守る）。
/// </para>
/// </remarks>
internal static class SyncModelDimensions
{
    /// <summary>網羅しない組の照合の範囲（直結・新しいエンジンの端末の乱数の種）</summary>
    public const string EngineScope = "engine";

    /// <summary>同期のモード</summary>
    public const string Mode = "Mode";

    /// <summary>競合ポリシー</summary>
    public const string Policy = "Policy";

    /// <summary>種の組（種を 4 で割った余り）</summary>
    public const string Group = "Group";

    /// <summary>操作の書き手</summary>
    public const string Actor = "Actor";

    /// <summary>操作の種類</summary>
    public const string OpFamily = "OpFamily";

    /// <summary>端末の書き込みの経路</summary>
    public const string Via = "Via";

    /// <summary>一意な値を付け替える表（一意な値の形の操作だけ）</summary>
    public const string UniqueTable = "UniqueTable";

    /// <summary>同期の操作の削除伝搬</summary>
    public const string PropagateDeletes = "PropagateDeletes";

    /// <summary>同期の操作で除外した表</summary>
    public const string Excluded = "Excluded";

    /// <summary>同期の操作のダウンロードのバッチの大きさ</summary>
    public const string Batch = "Batch";

    /// <summary>同期の操作で blob を運ぶか</summary>
    public const string Blobs = "Blobs";

    /// <summary>仕掛けた失敗の種類</summary>
    public const string FaultKind = "FaultKind";

    /// <summary>挿入の手のキーの出どころ（自分の新しいキーか、ほかの書き手の DB から選んだキーか）</summary>
    public const string KeyOrigin = "KeyOrigin";

    /// <summary>一意な値を新しく書く手の値の形</summary>
    public const string Spelling = "Spelling";

    /// <summary>blob を書く手の blob の大きさ</summary>
    public const string PayloadSize = "PayloadSize";

    /// <summary>主キーの付け替えの手が動かす行の blob を書く文の組み立て方（付け替えでない操作は none）</summary>
    public const string RekeyStatement = "RekeyStatement";

    /// <summary>因子：世界の端末の数（種の番号から決まる世界の形＝SyncModelWorldShape）</summary>
    public const string Devices = "Devices";

    /// <summary>因子：操作の端末の最初の形（種の番号から決まる世界の形＝SyncModelWorldShape.Preloads）</summary>
    public const string Preload = "Preload";

    // 挿入でない操作の、キーの出どころの水準
    private const string NotInsert = "not-insert";
    private const string OwnKey = "own";
    private const string StolenKey = "stolen";
    private const string ReusedKey = "reused";

    // 主キーの付け替えでない操作の、文の組み立て方の水準
    private const string NotRekey = "none";

    // 一意な値を新しく書かない操作の、値の形の水準
    private const string NoSpelling = "none";

    // blob を書かない操作の、大きさの水準
    private const string NoPayload = "none";
    private const string SmallPayload = "small";
    private const string LargePayload = "large";

    // 同期の操作で 2 表・3 表を除外した水準
    private const string TwoExcluded = "two";
    private const string ThreeExcluded = "three";

    // 失敗の仕掛けでない操作の、失敗の種類の水準
    private const string NotFault = "not-fault";

    // 同期の操作でない操作の、同期の設定の因子の水準
    private const string NotSync = "not-sync";

    // 同期の操作の、除外する表が無い水準
    private const string NoExclusion = "none";

    // 一意な値の形でない操作の、表の水準
    internal const string NoUniqueTable = "none";

    // 操作の種類の水準
    private const string Write = "write";
    private const string UniqueReuse = "unique-reuse";
    internal const string Reinsert = "reinsert";
    private const string Payload = "payload";
    internal const string FailingWrite = "failing-write";
    internal const string DeleteStub = "delete-stub";
    internal const string DeleteHeld = "delete-held";
    internal const string Sync = "sync";
    private const string Upload = "upload";
    internal const string Download = "download";
    private const string Fault = "fault";
    private const string ReleaseTake = SyncModelGenerator.ReleaseTakeShape;
    private const string ReleaseTakeChain = SyncModelGenerator.ReleaseTakeChainShape;
    private const string DeleteTake = SyncModelGenerator.DeleteTakeShape;
    private const string DeleteTakeReparent = SyncModelGenerator.DeleteTakeReparentShape;
    internal const string ExactSwap = SyncModelGenerator.ExactSwapShape;
    internal const string Rotation = SyncModelGenerator.RotationShape;
    internal const string Pin = "pin";
    internal const string MirrorImport = "mirror-import";
    internal const string Rekey = "rekey";
    internal const string DeleteAll = "delete-all";

    /// <summary>一意な値の付け替えの形（<see cref="SyncModelGenerator"/> の TryUniqueShape）</summary>
    private static readonly string[] UniqueShapeFamilies =
    [
        ReleaseTake,
        ReleaseTakeChain,
        DeleteTake,
        DeleteTakeReparent,
        ExactSwap,
        Rotation,
    ];

    /// <summary>同期の呼び出しの操作の種類</summary>
    private static readonly string[] SyncFamilies = [Sync, Upload, Download];

    // 経路の水準（書き込みの経路を持たない操作と、経路を使わないサーバーの他者の書き込み）
    internal const string NoVia = "None";

    // 種の組の水準
    private const string Plain = "plain";
    private const string Extras = "extras";
    private const string Faults = "faults";
    private const string ExtrasFaults = "extras-faults";

    /// <summary>Extras の組だけが作る操作の種類（<see cref="SyncModelGenerator"/> の TryExtra）</summary>
    private static readonly string[] ExtraFamilies =
    [
        Reinsert,
        DeleteStub,
        DeleteHeld,
        FailingWrite,
    ];

    /// <summary>
    /// 書き込みの経路を持たない操作の種類（同期の呼び出し・失敗の仕掛けと、端末の記録しない写し。どれも端末のもので、サーバーの
    /// 他者は持たない）
    /// </summary>
    private static readonly string[] NonWriteFamilies =
    [
        Sync,
        Upload,
        Download,
        Fault,
        MirrorImport,
    ];

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.SyncModel,
            [
                new Factor(
                    Mode,
                    Enum.GetValues<SyncMode>()
                        .Select(value => new Level(value.ToString(), AxisMember.Of(value)))
                        .ToList(),
                    "種の番号から決める同期のモード（種の中で固定。種を 4 で割った商をモード×ポリシーの 6 組へ順に配る）",
                    AxisMember.Property(typeof(SyncOptions), nameof(SyncOptions.Mode))
                ),
                new Factor(
                    Policy,
                    Enum.GetValues<SyncConflictPolicy>()
                        .Select(value => new Level(value.ToString(), AxisMember.Of(value)))
                        .ToList(),
                    "種の番号から決める競合ポリシー（種の中で固定。モードと同じ配り方）",
                    AxisMember.Property(typeof(SyncOptions), nameof(SyncOptions.ConflictPolicy))
                ),
                new Factor(
                    Group,
                    [
                        new Level(Plain),
                        new Level(Extras),
                        new Level(Faults),
                        new Level(ExtrasFaults),
                    ],
                    "種を 4 で割った余り（0＝足さない・1＝Extras〔キーだけのスタブ・持っていた実体での削除・同じキーでの作り直し・失敗する書き込み〕・2＝Faults〔失敗の注入〕・3＝両方）"
                ),
                new Factor(
                    Devices,
                    [
                        .. new[]
                        {
                            SyncModelWorldShape.TwoDevices,
                            SyncModelWorldShape.ThreeDevices,
                        }.Select(devices => new Level(DevicesLevel(devices.Count))),
                    ],
                    "世界の端末の数（既存の範囲の種・決定的なシナリオ・網羅の行は 2 台、広い世界の種〔SyncModelWorldShape.WideSeedBase から〕は 3 台。種の番号から決め、乱数を引かない）"
                ),
                new Factor(
                    Preload,
                    [
                        .. Enum.GetValues<ModelPreload>()
                            .Select(value => new Level(value.ToString(), AxisMember.Of(value))),
                    ],
                    "操作の書き手の最初の形（ModelPreload。None＝最初の行を持たない〔端末は空から始め静かな同期でそろえる・サーバーの他者は初期データのまま〕・Refresh＝洗い替えで作る・Journaled＝最初の同期の前に Repository 越しに書く・Untracked＝最初の同期の前に Repository を通らずに入れる。既存の範囲の種・決定的なシナリオ・網羅の行は None、広い世界の種は端末ごとに種の番号から回す。サーバーの他者は None）"
                ),
                new Factor(
                    Actor,
                    Enum.GetValues<ModelActor>()
                        .Select(value => new Level(value.ToString()))
                        .ToList(),
                    "操作の書き手（同期・失敗の仕掛けは対象の端末）"
                ),
                new Factor(
                    OpFamily,
                    [
                        new Level(Write),
                        new Level(UniqueReuse),
                        new Level(Reinsert),
                        new Level(Payload),
                        new Level(FailingWrite),
                        new Level(DeleteStub),
                        new Level(DeleteHeld),
                        new Level(Sync),
                        new Level(Upload),
                        new Level(Download),
                        new Level(Fault),
                        new Level(ReleaseTake),
                        new Level(ReleaseTakeChain),
                        new Level(DeleteTake),
                        new Level(DeleteTakeReparent),
                        new Level(ExactSwap),
                        new Level(Rotation),
                        new Level(Pin),
                        new Level(MirrorImport),
                        new Level(Rekey),
                        new Level(DeleteAll),
                    ],
                    "操作の種類（delete-all＝端末のイベントの表の全行を生の SQL の 1 つの文で消す〔6 本目の乱数で端末のイベントの削除を置き換える〕／rekey＝端末の品目の主キーを生の SQL で付け替える〔新しいキー・端末が消したキー・仮のキー経由の入れ替え。5 本目の乱数で品目の更新を置き換える〕／exact-swap＝2 行の一意な値を仮の値を挟んで厳密に入れ替える／rotation＝3 行の一意な値を仮の値を挟んで回す（どちらも release-take の形を 4 本目の乱数で閉じる）／pin＝フォルダーのピン留め（表どうしの循環の列）を品目か null へ書く／mirror-import＝端末の行を、記録させずにサーバーの今の行の内容と版の列で書き換える／write＝行の追加・更新・削除 1 つ／unique-reuse＝一意な値を手放す削除と、同じ値の別のキーの挿入の組／reinsert＝同じキーで消して作り直す組／payload＝blob の書き込み／failing-write＝業務の書き込みが失敗する形／delete-stub・delete-held＝キーだけのスタブ・持っていた実体のグラフ保存での削除／sync・upload・download＝同期の呼び方／fault＝失敗の仕掛け／release-take＝更新で一意な値を空け、別の行がその値を更新で取る（4m-D3）／release-take-chain＝その 3 行の連鎖／delete-take＝行を消して値を空け、別の行がその値を更新で取る（4m-B3 の材料）／delete-take-reparent＝消す行の値を別の行が取って別の親へ付け替え、元の親を消す（4m-D4））"
                ),
                new Factor(
                    Via,
                    [
                        new Level(nameof(ModelWriteVia.Direct)),
                        new Level(nameof(ModelWriteVia.Graph)),
                        new Level(nameof(ModelWriteVia.Sql)),
                        new Level(NoVia),
                    ],
                    "端末の書き込みの経路（直接の CRUD かグラフ保存か、主キーの付け替えと表の全行の削除だけが通る生の SQL か。経路を持たない操作とサーバーの他者の書き込みは None）"
                ),
                new Factor(
                    UniqueTable,
                    [
                        new Level(ModelTables.Items),
                        new Level(ModelTables.Folders),
                        new Level(NoUniqueTable),
                    ],
                    "一意な値の形の操作が付け替える表（品目の code・フォルダーの name。unique-reuse は品目。それ以外の操作は none）"
                ),
                new Factor(
                    PropagateDeletes,
                    [new Level("True"), new Level("False"), new Level(NotSync)],
                    "同期の操作の削除伝搬（同期の操作ごとに乱数で選ぶ。false は SyncModelGenerator.PropagateDeletesOffRate の割合。同期でない操作は not-sync）",
                    AxisMember.Property(typeof(SyncOptions), nameof(SyncOptions.PropagateDeletes))
                ),
                new Factor(
                    Excluded,
                    [
                        new Level(NoExclusion),
                        .. ModelTables.All.Select(table => new Level(table)),
                        new Level(TwoExcluded),
                        new Level(ThreeExcluded),
                        new Level(NotSync),
                    ],
                    "同期の操作で実行の範囲から外した表（同期の 15% で 1 つ。その半分は 2 本目の乱数で 1〜2 表を重ね、2 表・3 表の水準は表を問わない。同期でない操作は not-sync）",
                    AxisMember.Property(
                        typeof(SyncOptions),
                        nameof(SyncOptions.ExcludedEntityTypes)
                    )
                ),
                new Factor(
                    Batch,
                    [
                        .. SyncModelGenerator.Batches.Select(size => new Level(
                            size.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        )),
                        new Level(NotSync),
                    ],
                    "同期の操作のダウンロードのバッチの大きさ（SyncModelGenerator.Batches から選ぶ。同期でない操作は not-sync）",
                    AxisMember.Property(typeof(SyncOptions), nameof(SyncOptions.DownloadBatchSize))
                ),
                new Factor(
                    Blobs,
                    [new Level("True"), new Level("False"), new Level(NotSync)],
                    "同期の操作で除外した blob を運ぶか（乱数の同期は常に運ぶ。運ばない水準は網羅しない組に受け入れる。同期でない操作は not-sync）",
                    AxisMember.Property(
                        typeof(SyncOptions),
                        nameof(SyncOptions.IncludeUnboundedBinary)
                    )
                ),
                new Factor(
                    FaultKind,
                    [
                        .. Enum.GetValues<ModelFaultKind>()
                            .Select(kind => new Level(kind.ToString())),
                        new Level(NotFault),
                    ],
                    "仕掛けた失敗の種類（失敗の仕掛けでない操作は not-fault）"
                ),
                new Factor(
                    KeyOrigin,
                    [
                        new Level(OwnKey),
                        new Level(StolenKey),
                        new Level(ReusedKey),
                        new Level(NotInsert),
                    ],
                    "挿入の手のキーの出どころ（own＝自分の新しいキーか、その手の形が決めるキー／stolen＝2 本目の乱数で、ほかの書き手の DB にあって自分の DB に無いキーを選んだ＝サーバーで同じキーの挿入がぶつかる／reused＝6 本目の乱数で、どの書き手の DB にももう無い消えたキーを選んだ（品目・フォルダーの単独の挿入）／挿入でない操作は not-insert）"
                ),
                new Factor(
                    Spelling,
                    [
                        .. Enum.GetValues<UniqueSpelling>()
                            .Select(value => new Level(value.ToString())),
                        new Level(NoSpelling),
                    ],
                    "一意な値（フォルダーの name・品目の code）を新しく書く手の値の形（Fresh＝種の中で一意な ASCII の値／ほかは 2 本目の乱数で置き換えた別表記＝UniqueSpelling。一意な値を新しく書かない操作は none）"
                ),
                new Factor(
                    PayloadSize,
                    [new Level(SmallPayload), new Level(LargePayload), new Level(NoPayload)],
                    "blob を書く手（品目の挿入・blob の書き込み）の blob の大きさ（small＝6 バイト／large＝2 本目の乱数で SyncModelGenerator.LargePayloadBytes へ伸ばした値／blob を書かない操作は none）"
                ),
                new Factor(
                    RekeyStatement,
                    [
                        .. Enum.GetValues<RekeyBlobWrite>()
                            .Select(value => new Level(value.ToString())),
                        new Level(NotRekey),
                    ],
                    "主キーの付け替えの手が動かす行の blob を書く文の組み立て方（None＝キーだけ／BeforeMove＝blob を書いてから別の文でキーを変える／WithMove＝キーと blob を 1 つの文で変える。6 本目の乱数で選ぶ。付け替えでない操作は none）"
                ),
            ],
            [
                new FactorGroup(Mode, Policy, OpFamily),
                new FactorGroup(Policy, OpFamily, PropagateDeletes),
                new FactorGroup(Actor, OpFamily, UniqueTable),
                new FactorGroup(Preload, Mode, Policy),
            ],
            IsValid
        );

    /// <summary>新しいエンジンの端末の乱数の種の網羅しない組の一覧（範囲は <see cref="EngineScope"/> だけ）</summary>
    public static CoverageGapSet EngineGaps { get; } = GapsFor(EngineScope);

    /// <summary>網羅しない組の一覧を、照合の範囲を付けて作る</summary>
    private static CoverageGapSet GapsFor(string scope) =>
        CoverageGap.Set(
            EngineIds.SyncModel,
            [
                // サーバーの他者の Extras の操作・グラフ保存の失敗する書き込み・表を除外したダウンロードは、乱数の種で作れないか
                // 欠ける組なので、網羅の行（SyncModelCoverageRows）が種の前に流して埋める
                .. Table
                    .Factors.Where(factor => factor.Name != Blobs)
                    .Select(factor =>
                        CoverageGap.AcceptedMatching(
                            scope,
                            "P2-3",
                            "blob を運ぶかは端末ごとに一貫させる製品の割り切り（docs/code-generation-sync.md の「Unbounded binary columns」の節の「Choose once per device whether to carry the columns, and keep to it.」）。運ばない実行を挟むと、その間に動いた行の blob は後の運ぶ実行でも動かず、収束の表明が成り立たないので、乱数の同期は常に運ぶ（運ばない実行は決定的なシナリオ n12-* が受け持つ）",
                            factor.Name,
                            Blobs,
                            (_, blobs) => blobs == "False"
                        )
                    ),
                // サーバーの他者（経路を持たない書き込み＝Via=None も同じ書き手）は、ぶつかり得る別表記を書かない
                CoverageGap.AcceptedMatching(
                    scope,
                    "G4",
                    ServerSpellingReason,
                    Actor,
                    Spelling,
                    (actor, spelling) =>
                        actor == nameof(ModelActor.Server) && IsCollidingSpelling(spelling)
                ),
                CoverageGap.AcceptedMatching(
                    scope,
                    "G4",
                    ServerSpellingReason,
                    Via,
                    Spelling,
                    (via, spelling) => via == NoVia && IsCollidingSpelling(spelling)
                ),
            ]
        );

    private const string ServerSpellingReason =
        "サーバーの他者はサーバーの DB へ直接書き、生成器は書き手の DB で成功する手だけを選ぶ。ほかの行と同じ値（Exact・Empty の 2 人目）はどの DB でも断られ、大文字小文字・末尾の空白だけの違い（AsciiCase・NonAsciiCase・TrailingSpace）は SQL Server の既定の照合順序が同じ値として断る（docs/code-generation-sync.ja.md「既知の割り切り」の一意な値の照合順序の項。英語版は docs/code-generation-sync.md「Bidirectional sync support (--generate-sync-support)」の Known limitations）。サーバー役が SQLite か SQL Server かで手の成否が変わるので、サーバーの他者には書かせない（端末が書いた別表記をサーバーが断る形は端末の手が持つ）";

    /// <summary>サーバーでほかの行とぶつかり得る値の形（サーバーの他者が書かない形）</summary>
    private static bool IsCollidingSpelling(string spelling) =>
        spelling
            is nameof(UniqueSpelling.Exact)
                or nameof(UniqueSpelling.AsciiCase)
                or nameof(UniqueSpelling.NonAsciiCase)
                or nameof(UniqueSpelling.TrailingSpace)
                or nameof(UniqueSpelling.Empty);

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.SyncModel,
            "Random",
            "同期のモデル（乱数の操作の列）",
            Table,
            SyncModelScenarios.All.Count + SyncModelCoverageRows.Table.Count,
            [
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelCoverageRows.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelDeviceFacets.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelDimensions.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelDirectRuns.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelExpectationOperations.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelFaults.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelGenerator.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelJudgeBreaks.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelKnownFailures.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelOperations.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelRun.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelRun.Expect.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelRun.Ledger.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelRuntimeTests.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelScenarioLedger.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelScenarios.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelScenarios.Engine.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelScenarios.Engine.Blobs.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelScenarios.Engine.Conflicts.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelScenarios.Engine.ForeignKeys.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelScenarios.Engine.PropagationLww.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelScenarios.Engine.Refresh.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelScenarios.Judge.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelServer.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelSmallChunkScenarioRuns.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelTransportRuntimeTests.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelTransports.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncModelWorld.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncSupportAdoSqliteEngineRuntimeTests.cs",
                "tests/QuickER.Tests.Integration/GeneratedRuntime/SyncSupportSmallChunkTransportRuntimeTests.cs",
            ],
            [
                "src/QuickER.Runtime.Sync",
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_10_Sync.scriban",
            ]
        );

    /// <summary>1 歩で生成器が返した操作を、実行の前にケースとして数える（乱数を引かない）</summary>
    /// <param name="counter">数える先</param>
    /// <param name="generator">操作を返した生成器（コンストラクタで決めたプロパティだけを読む）</param>
    /// <param name="ops">その歩の操作</param>
    public static void Observe(
        CoverageCounter counter,
        SyncModelGenerator generator,
        IReadOnlyList<ModelOp> ops
    ) =>
        Observe(
            counter,
            generator.Mode,
            generator.Policy,
            generator.Extras,
            generator.Faults,
            generator.Shape,
            ops
        );

    /// <summary>
    /// 1 歩の操作を、生成器の代わりに宣言したモード・ポリシー・種の組で数える（網羅の行 <see cref="SyncModelCoverageRows"/> が使う）
    /// </summary>
    /// <param name="counter">数える先</param>
    /// <param name="mode">同期のモード</param>
    /// <param name="policy">競合ポリシー</param>
    /// <param name="extras">Extras の操作を含む組か</param>
    /// <param name="faults">失敗の仕掛けを含む組か</param>
    /// <param name="shape">世界の形（端末の数と端末ごとの最初の形）</param>
    /// <param name="ops">その歩の操作</param>
    public static void Observe(
        CoverageCounter counter,
        SyncMode mode,
        SyncConflictPolicy policy,
        bool extras,
        bool faults,
        SyncModelWorldShape shape,
        IReadOnlyList<ModelOp> ops
    )
    {
        foreach (var assignment in Assignments(mode, policy, extras, faults, shape, ops))
        {
            counter.Observe(assignment);
        }
    }

    /// <summary>
    /// 1 歩の操作ごとの割り当て（<see cref="Observe"/> が数える値。網羅の行の期待の組の検査
    /// <see cref="SyncModelCoverageRows.MissingTupleProblems"/> も同じ値を読む）
    /// </summary>
    /// <param name="mode">同期のモード</param>
    /// <param name="policy">競合ポリシー</param>
    /// <param name="extras">Extras の操作を含む組か</param>
    /// <param name="faults">失敗の仕掛けを含む組か</param>
    /// <param name="shape">世界の形（端末の数と端末ごとの最初の形）</param>
    /// <param name="ops">その歩の操作</param>
    public static IEnumerable<IReadOnlyDictionary<string, string>> Assignments(
        SyncMode mode,
        SyncConflictPolicy policy,
        bool extras,
        bool faults,
        SyncModelWorldShape shape,
        IReadOnlyList<ModelOp> ops
    )
    {
        var families = Families(ops);
        var group = (extras, faults) switch
        {
            (false, false) => Plain,
            (true, false) => Extras,
            (false, true) => Faults,
            _ => ExtrasFaults,
        };

        for (var i = 0; i < ops.Count; i++)
        {
            yield return new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [Mode] = mode.ToString(),
                [Policy] = policy.ToString(),
                [Group] = group,
                [Devices] = DevicesLevel(shape.Devices.Count),
                [Preload] = PreloadOf(shape, ops[i]),
                [Actor] = ActorOf(ops[i]),
                [OpFamily] = families[i],
                [Via] = ViaOf(ops[i]),
                [UniqueTable] = UniqueTableOf(ops, families[i]),
                [PropagateDeletes] = ops[i] is ModelSyncOp sync
                    ? sync.PropagateDeletes.ToString()
                    : NotSync,
                [Excluded] = ops[i] switch
                {
                    ModelSyncOp { Excluded.Count: 0 } => NoExclusion,
                    ModelSyncOp { Excluded: [var table] } => table,
                    ModelSyncOp { Excluded.Count: 2 } => TwoExcluded,
                    ModelSyncOp { Excluded.Count: 3 } => ThreeExcluded,
                    ModelSyncOp other => string.Join(",", other.Excluded),
                    _ => NotSync,
                },
                [KeyOrigin] = ops[i] switch
                {
                    ModelWriteOp { StolenKey: true } => StolenKey,
                    ModelWriteOp { ReusedKey: true } => ReusedKey,
                    ModelWriteOp write when IsAdd(write) => OwnKey,
                    _ => NotInsert,
                },
                [Spelling] = ops[i] is ModelWriteOp { Spelling: { } spelling }
                    ? spelling.ToString()
                    : NoSpelling,
                [RekeyStatement] = ops[i] is RekeyItemOp rekeyed
                    ? rekeyed.BlobWrite.ToString()
                    : NotRekey,
                [PayloadSize] = ops[i] switch
                {
                    AddItemOp { PayloadHex: var hex } => SizeOf(hex),
                    WritePayloadOp { PayloadHex: var hex } => SizeOf(hex),
                    _ => NoPayload,
                },
                [Batch] = ops[i] is ModelSyncOp batched
                    ? batched.BatchSize.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : NotSync,
                [FaultKind] = ops[i] is ArmFaultOp armed ? armed.Kind.ToString() : NotFault,
                [Blobs] = ops[i] is ModelSyncOp carried ? carried.IncludeBlobs.ToString() : NotSync,
            };
        }
    }

    /// <summary>blob の 16 進の長さから大きさの水準を決める</summary>
    private static string SizeOf(string hex) =>
        hex.Length / 2 >= SyncModelGenerator.LargePayloadBytes ? LargePayload : SmallPayload;

    /// <summary>一意な値の形の操作が付け替える表（形でない操作は none。unique-reuse は品目の code を使う）</summary>
    private static string UniqueTableOf(IReadOnlyList<ModelOp> ops, string family) =>
        ops is ModelShapeStep step ? step.Table
        : family == UniqueReuse ? ModelTables.Items
        : NoUniqueTable;

    /// <summary>
    /// 歩の操作ごとの種類。削除と挿入の 2 つの組は、同じキーなら作り直し、違うキーなら一意な値の付け替えとして 2 つとも数える
    /// （知らない操作の型は型の名前を返し、宣言していない水準として観測が断る）
    /// </summary>
    private static string[] Families(IReadOnlyList<ModelOp> ops)
    {
        if (ops is ModelShapeStep step)
        {
            return [.. ops.Select(_ => step.Shape)];
        }

        if (
            ops.Count == 2
            && ops[0] is ModelWriteOp first
            && IsDelete(first)
            && ops[1] is ModelWriteOp second
            && IsAdd(second)
            && !first.ExpectFailure
            && !second.ExpectFailure
            && string.Equals(first.Table, second.Table, StringComparison.Ordinal)
        )
        {
            var family = string.Equals(first.KeyText, second.KeyText, StringComparison.Ordinal)
                ? Reinsert
                : UniqueReuse;

            return [family, family];
        }

        return ops.Select(Family).ToArray();
    }

    private static string Family(ModelOp op) =>
        op switch
        {
            ModelSyncOp { Kind: ModelSyncKind.Sync } => Sync,
            ModelSyncOp { Kind: ModelSyncKind.Upload } => Upload,
            ModelSyncOp { Kind: ModelSyncKind.Download } => Download,
            ArmFaultOp => Fault,
            MirrorServerRowOp => MirrorImport,
            RekeyItemOp { ExpectFailure: false } => Rekey,
            DeleteAllEventsOp { ExpectFailure: false } => DeleteAll,
            PinFolderOp { ExpectFailure: false } => Pin,
            DeleteStubOp => DeleteStub,
            DeleteHeldOp => DeleteHeld,
            ModelWriteOp { ExpectFailure: true } => FailingWrite,
            WritePayloadOp => Payload,
            ModelWriteOp write when IsAdd(write) || IsUpdate(write) || IsDelete(write) => Write,
            _ => op.GetType().Name,
        };

    private static bool IsAdd(ModelWriteOp op) =>
        op is AddFolderOp or AddLabelOp or AddItemOp or AddEventOp;

    private static bool IsUpdate(ModelWriteOp op) =>
        op is UpdateFolderOp or UpdateLabelOp or UpdateItemOp or UpdateEventOp;

    private static bool IsDelete(ModelWriteOp op) =>
        op is DeleteFolderOp or DeleteLabelOp or DeleteItemOp or DeleteEventOp;

    private static string ActorOf(ModelOp op) =>
        op switch
        {
            ModelWriteOp write => write.Actor.ToString(),
            ModelSyncOp sync => sync.Device.ToString(),
            ArmFaultOp fault => fault.Device.ToString(),
            MirrorServerRowOp mirror => mirror.Device.ToString(),
            _ => $"(no actor: {op.GetType().Name})",
        };

    /// <summary>操作の書き手の最初の形の水準（サーバーの他者は None）</summary>
    private static string PreloadOf(SyncModelWorldShape shape, ModelOp op) =>
        op switch
        {
            ModelWriteOp write => shape.PreloadOf(write.Actor).ToString(),
            ModelSyncOp sync => shape.PreloadOf(sync.Device).ToString(),
            ArmFaultOp fault => shape.PreloadOf(fault.Device).ToString(),
            MirrorServerRowOp mirror => shape.PreloadOf(mirror.Device).ToString(),
            _ => $"(no actor: {op.GetType().Name})",
        };

    private static string ViaOf(ModelOp op) =>
        op is ModelWriteOp write && write.Actor != ModelActor.Server ? write.Via.ToString() : NoVia;

    /// <summary>端末の数の水準の名前</summary>
    private static string DevicesLevel(int count) =>
        count.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>原理的に起こり得ない組み合わせのときだけ偽（判断に要る因子が割り当てに無ければ真）</summary>
    private static bool IsValid(IReadOnlyDictionary<string, string> assignment)
    {
        assignment.TryGetValue(Group, out var group);
        assignment.TryGetValue(Actor, out var actor);
        assignment.TryGetValue(Devices, out var devices);
        assignment.TryGetValue(Preload, out var preload);
        assignment.TryGetValue(OpFamily, out var family);
        assignment.TryGetValue(Via, out var via);

        // 端末 3 は 3 台の世界にしかいない（世界の端末の定義）
        if (actor == nameof(ModelActor.Device3) && devices == DevicesLevel(2))
        {
            return false;
        }

        // 2 台の世界の端末は空から始める（最初の形を回すのは広い世界の種だけ＝世界の形の定義）
        if (
            devices == DevicesLevel(2)
            && preload is not null
            && preload != nameof(ModelPreload.None)
        )
        {
            return false;
        }

        // サーバーの他者は最初の行を持たない（水準の定義）
        if (
            actor == nameof(ModelActor.Server)
            && preload is not null
            && preload != nameof(ModelPreload.None)
        )
        {
            return false;
        }

        // Group の水準は「Extras の操作を足すか・失敗の仕掛けを足すか」そのものの定義なので、足さない組に
        // その操作が現れることは定義から起こり得ない
        if (family is not null && group is not null)
        {
            if (ExtraFamilies.Contains(family) && group is Plain or Faults)
            {
                return false;
            }

            if (family == Fault && group is Plain or Extras)
            {
                return false;
            }
        }

        // サーバーの他者は端末でない（同期エンジン・記録のトリガー・保存のフックを持たない）ので、同期の呼び出しも失敗の仕掛けも
        // 受け取らない
        if (
            family is not null
            && actor == nameof(ModelActor.Server)
            && NonWriteFamilies.Contains(family)
        )
        {
            return false;
        }

        // 同期の呼び出しと失敗の仕掛けは書き込みでないので、書き込みの経路を持たない
        if (
            family is not null
            && via is not null
            && NonWriteFamilies.Contains(family)
            && via != NoVia
        )
        {
            return false;
        }

        // サーバーの他者の書き込みは端末の経路を使わない（サーバー役のリポジトリへ直接書く＝ApplyOnServerAsync は経路を見ない）
        if (actor == nameof(ModelActor.Server) && via is not null && via != NoVia)
        {
            return false;
        }

        // 端末の書き込みは、必ずどれかの経路（直接の CRUD・グラフ保存・主キーの付け替えの生の SQL）を通る
        if (
            family is not null
            && actor is not null
            && via == NoVia
            && actor != nameof(ModelActor.Server)
            && !NonWriteFamilies.Contains(family)
        )
        {
            return false;
        }

        // 主キーの付け替えは端末の生の SQL と定義した操作で、生の SQL の経路を通るのは主キーの付け替えだけ（サーバーの他者は
        // 生の SQL の経路を持たない）
        if (
            family is not null
            && via is not null
            && (via == nameof(ModelWriteVia.Sql)) != (family is Rekey or DeleteAll)
        )
        {
            return false;
        }

        if (family is Rekey or DeleteAll && actor == nameof(ModelActor.Server))
        {
            return false;
        }

        // 文の組み立て方は主キーの付け替えだけが持つ（付け替えでない操作は none と定義した水準）。付け替えは端末の生の SQL の手
        if (assignment.TryGetValue(RekeyStatement, out var statement))
        {
            var rekeyed = statement != NotRekey;

            if (
                family is not null && (family == Rekey) != rekeyed
                || rekeyed && actor == nameof(ModelActor.Server)
                || rekeyed && via is not null && via != nameof(ModelWriteVia.Sql)
            )
            {
                return false;
            }

            // 付け替えは書き込みの手で、同期の設定・失敗の種類・挿入のキー・一意な値の形・blob の大きさ・付け替える表を持たない
            if (
                rekeyed
                && (
                    new[] { PropagateDeletes, Excluded, Batch, Blobs }.Any(setting =>
                        assignment.TryGetValue(setting, out var value) && value != NotSync
                    )
                    || assignment.TryGetValue(FaultKind, out var rekeyFault)
                        && rekeyFault != NotFault
                    || assignment.TryGetValue(KeyOrigin, out var rekeyKey) && rekeyKey != NotInsert
                    || assignment.TryGetValue(Spelling, out var rekeySpell)
                        && rekeySpell != NoSpelling
                    || assignment.TryGetValue(PayloadSize, out var rekeyBlob)
                        && rekeyBlob != NoPayload
                    || assignment.TryGetValue(UniqueTable, out var rekeyUnique)
                        && rekeyUnique != NoUniqueTable
                )
            )
            {
                return false;
            }
        }

        // 生の SQL の経路（主キーの付け替え）は、一意な値の形・挿入のキー・一意な値の新しい書き込み・blob の書き込みの手を持たない
        // （付け替えは行の内容を変えずにキーだけを移す手と定義した）
        if (via == nameof(ModelWriteVia.Sql))
        {
            if (
                assignment.TryGetValue(UniqueTable, out var rekeyTable)
                    && rekeyTable != NoUniqueTable
                || assignment.TryGetValue(KeyOrigin, out var rekeyOrigin)
                    && rekeyOrigin != NotInsert
                || assignment.TryGetValue(Spelling, out var rekeySpelling)
                    && rekeySpelling != NoSpelling
                || assignment.TryGetValue(PayloadSize, out var rekeySize) && rekeySize != NoPayload
            )
            {
                return false;
            }
        }

        // blob の書き込み（Write{列}Async）にはグラフ保存の形が無い（グラフ保存は除外した blob を書かない）
        if (family == Payload && via == nameof(ModelWriteVia.Graph))
        {
            return false;
        }

        // キーだけのスタブ・持っていた実体での削除は、RowState=Removed を付けた実体のグラフ保存として定義した操作
        if (family is DeleteStub or DeleteHeld && via == nameof(ModelWriteVia.Direct))
        {
            return false;
        }

        // 同期の設定（削除伝搬・除外・バッチ・blob）は同期の操作だけが持つ（同期でない操作は not-sync と定義した水準）。
        // 同期の操作は端末のもので、書き込みの経路も付け替える表も持たないので、それらを持つ割り当ても not-sync だけ
        var settings = new[] { PropagateDeletes, Excluded, Batch, Blobs }
            .Where(assignment.ContainsKey)
            .Select(setting => assignment[setting] == NotSync)
            .Distinct()
            .ToList();

        if (settings.Count > 1)
        {
            return false;
        }

        if (settings.Count == 1)
        {
            var notSync = settings[0];

            if (family is not null && SyncFamilies.Contains(family) == notSync)
            {
                return false;
            }

            if (
                !notSync
                && (
                    actor == nameof(ModelActor.Server)
                    || (via is not null && via != NoVia)
                    || (
                        assignment.TryGetValue(UniqueTable, out var table) && table != NoUniqueTable
                    )
                )
            )
            {
                return false;
            }
        }

        // 失敗の種類は失敗の仕掛けだけが持つ（仕掛けは端末のもので、経路も同期の設定も付け替える表も持たない）
        if (assignment.TryGetValue(FaultKind, out var faultKind) && faultKind != NotFault)
        {
            if (
                (family is not null && family != Fault)
                || actor == nameof(ModelActor.Server)
                || (via is not null && via != NoVia)
                || settings is [false]
                || (
                    assignment.TryGetValue(UniqueTable, out var faultTable)
                    && faultTable != NoUniqueTable
                )
                || (group is Plain or Extras)
            )
            {
                return false;
            }
        }
        else if (faultKind == NotFault && family == Fault)
        {
            return false;
        }

        // 付け替える表は一意な値の形の操作だけが持つ（unique-reuse は品目の code の削除と挿入と定義した操作）
        if (family is not null && assignment.TryGetValue(UniqueTable, out var uniqueTable))
        {
            var shaped = UniqueShapeFamilies.Contains(family);

            if (shaped == (uniqueTable == NoUniqueTable) && family != UniqueReuse)
            {
                return false;
            }

            if (family == UniqueReuse && uniqueTable != ModelTables.Items)
            {
                return false;
            }
        }

        assignment.TryGetValue(UniqueTable, out var table2);

        // 同期の設定・失敗の種類を持つ割り当ては同期の操作か失敗の仕掛けで、書き込みの印（キーの出どころ・値の形・blob の
        // 大きさ）を持たない
        var notWrite = settings is [false] || (faultKind is not null && faultKind != NotFault);

        // キーの出どころは挿入の手だけが持つ。挿入を含む操作の種類は write・unique-reuse・reinsert・failing-write だけで
        // （同期・失敗の仕掛け・blob の書き込み・削除のスタブ・一意な値の付け替えの形は挿入を含まない）、unique-reuse の
        // 挿入は品目の code を使う。stolen は単独の挿入（write）だけ：unique-reuse と failing-write の挿入は新しい自分の
        // キー、reinsert は消したキーと、その手の形がキーを決めると定義した
        if (assignment.TryGetValue(KeyOrigin, out var origin) && origin != NotInsert)
        {
            if (
                notWrite
                || (family is not null && !InsertFamilies.Contains(family))
                || (table2 is not null && table2 != NoUniqueTable && table2 != ModelTables.Items)
            )
            {
                return false;
            }

            if (
                origin is StolenKey or ReusedKey
                && (
                    (family is not null && family != Write)
                    || (table2 is not null && table2 != NoUniqueTable)
                )
            )
            {
                return false;
            }

            // 使い回したキーは品目・フォルダーの挿入だけが持ち、その挿入は一意な値（code・name）を必ず新しく書く
            if (
                origin == ReusedKey
                && assignment.TryGetValue(Spelling, out var reusedSpelling)
                && reusedSpelling == NoSpelling
            )
            {
                return false;
            }
        }

        // 一意な値の形は、一意な値を新しく書く単独の書き込み（フォルダー・品目の挿入とフォルダーの名前の更新＝write）だけが持つ
        if (assignment.TryGetValue(Spelling, out var spelling2) && spelling2 != NoSpelling)
        {
            if (
                notWrite
                || (family is not null && family != Write)
                || (table2 is not null && table2 != NoUniqueTable)
            )
            {
                return false;
            }
        }

        // blob の大きさは blob を書く手（品目の挿入・blob の書き込み）だけが持ち、blob の書き込みは必ず blob を書く
        if (assignment.TryGetValue(PayloadSize, out var size))
        {
            if (
                size != NoPayload
                && (
                    notWrite
                    || (family is not null && !PayloadFamilies.Contains(family))
                    || (
                        table2 is not null && table2 != NoUniqueTable && table2 != ModelTables.Items
                    )
                )
            )
            {
                return false;
            }

            // blob の書き込みと失敗する書き込み（途中で失敗するストリームの blob の書き込みか、code の重複する品目の挿入）は
            // 必ず blob を書く
            if (size == NoPayload && family is Payload or FailingWrite)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>挿入を含む操作の種類</summary>
    private static readonly string[] InsertFamilies = [Write, UniqueReuse, Reinsert, FailingWrite];

    /// <summary>blob を書く手（品目の挿入・blob の書き込み）を含む操作の種類</summary>
    private static readonly string[] PayloadFamilies =
    [
        Write,
        Payload,
        FailingWrite,
        Reinsert,
        UniqueReuse,
    ];
}
