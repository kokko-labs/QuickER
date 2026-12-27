using QuickER.CodeGen.CSharp;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.TestSupport;

/// <summary>名前を入力する入口 × 断る理由の総当たり（<c>Name/InputRefusals</c>）の次元表・網羅しない組の一覧・台帳の行</summary>
internal static class NameInputEntranceDimensions
{
    /// <summary>網羅しない組の照合の範囲</summary>
    public const string Scope = "name-input-entrances";

    /// <summary>入口</summary>
    public const string Entrance = "Entrance";

    /// <summary>理由</summary>
    public const string Reason = "Reason";

    /// <summary>次元表</summary>
    public static DimensionTable Table { get; } =
        new(
            EngineIds.Name,
            [
                new Factor(Entrance, EntranceLevels(), "名前を入力する入口とホスト"),
                new Factor(Reason, ReasonLevels(), "名前を断る理由"),
            ]
        );

    /// <summary>網羅しない組の一覧（全部の組を流すので空）</summary>
    public static CoverageGapSet Gaps { get; } = CoverageGap.Set(EngineIds.Name, []);

    /// <summary>台帳の行</summary>
    public static EngineDescriptor Descriptor { get; } =
        new(
            EngineIds.Name,
            "InputRefusals",
            "名前を入力する入口 × 断る理由の総当たり（画面の欄・置換・内蔵チャットと MCP のツール。取り込んだ使えない名前を持つ図の編集を止めないことも）",
            Table,
            0,
            [
                "tests/QuickER.Tests/TestSupport/NameInputEntrances.cs",
                "tests/QuickER.Tests/TestSupport/NameInputEntranceDimensions.cs",
                "tests/QuickER.Tests/Gui/ViewModels/NameInputEntranceTests.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/NameInputRules.cs",
                "src/QuickER.CodeGen.CSharp/NameInputMessages.cs",
                "src/QuickER.CodeGen.CSharp/ToolNameInputs.cs",
                "src/QuickER.Gui/ViewModels",
                "src/QuickER.Gui/Services/ErDiagramDynamicTools.cs",
                "src/QuickER.Mcp.Tools",
            ]
        );

    /// <summary>組 1 つを数える</summary>
    /// <param name="counter">数える先</param>
    /// <param name="entrance">入口</param>
    /// <param name="host">ホスト</param>
    /// <param name="reason">理由</param>
    public static void Observe(
        CoverageCounter counter,
        NameInputEntrance entrance,
        ToolHostKind host,
        NameInputRefusalReason reason
    ) =>
        counter.Observe(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [Entrance] = LevelOf(entrance, host),
                [Reason] = reason.ToString(),
            }
        );

    private static string LevelOf(NameInputEntrance entrance, ToolHostKind host) =>
        $"{entrance.Id}@{host}";

    private static List<Level> EntranceLevels() =>
        [
            .. NameInputEntrances.All.SelectMany(entrance =>
                entrance.Hosts.Select(host => new Level(LevelOf(entrance, host)))
            ),
        ];

    private static List<Level> ReasonLevels() =>
        [
            .. Enum.GetValues<NameInputRefusalReason>()
                .Select(value => new Level(value.ToString(), AxisMember.Of(value))),
        ];
}
