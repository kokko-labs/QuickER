using System.Collections.Generic;
using System.Linq;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>EditModel の居場所の列のエンジンの台帳の行（族ごとに 1 つの部分）</summary>
internal static class EditModelPlaceDescriptors
{
    /// <summary>族の表示の名前</summary>
    private static readonly Dictionary<string, string> Titles = new()
    {
        [PlFamilies.Owners.Name] =
            "EditModel の居場所の列：持ち主（1 つの行が居る一覧の数 × 外す手の順 × 片づけの全積・インメモリ）",
        [PlFamilies.Moves.Name] =
            "EditModel の居場所の列：移動（保存済みの行を移す入口 × 先の親の状態 × 移した後の手の全積・インメモリ）",
        [PlFamilies.Accepts.Name] =
            "EditModel の居場所の列：受け入れの入口（消した行を受け入れる口 × 下の行への手 × 戻しの全積・インメモリ）",
        [PlFamilies.Aways.Name] =
            "EditModel の居場所の列：外している間の手（行の前の状態 × 外す手 × 行へ当てる手 × 戻す先 × 保存の時期の全積・インメモリ）",
        [PlFamilies.AwayTouches.Name] =
            "EditModel の居場所の列：外した行と下の行への手（行のキーか下の行へ当てる手 × 当てる時期 × 行の口 × 戻すか × 保存の時期の全積・インメモリ）",
        [PlFamilies.Origins.Name] =
            "EditModel の居場所の列：移す前の側（移した先の新しい親の消し方 × 移す前の親の消し方 × 保存する根の全積・インメモリ）",
    };

    /// <summary>台帳の行（族の順）</summary>
    public static IReadOnlyList<EngineDescriptor> All { get; } =
    [
        .. PlFamilies.All.Select(family => new EngineDescriptor(
            EngineIds.GeneratedRuntime,
            family.Name,
            Titles[family.Name],
            family.Table,
            ScenarioCount: 0,
            [
                "tests/QuickER.Tests/GeneratedFixture/EditModelPlaceTests.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelPlaceEntranceTests.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelPlaceEntrances.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelPlaceNotGenerated.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelPlaceKnownFailures.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Owners.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Moves.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Accepts.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Aways.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.AwayTouches.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelPlaceFamilies.Origins.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelPlaceSteps.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelPlaceOracle.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelPlaceRunner.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.QueryFixture.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.SelfReference.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelPlaceWorld.InMemoryFixture.cs",
                "tests/QuickER.Tests/GeneratedFixture/EditModelAnswers.cs",
            ],
            [
                "src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/_03_EditModelsAndMappers.scriban",
                "src/QuickER.Runtime",
            ]
        )),
    ];
}
