using System.Collections;
using QuickER.CodeGen.CSharp;
using QuickER.Dialects;
using QuickER.Model;
using QuickER.Tests.CodeGen.CSharp.CodegenConfig.Judges;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.CodeGen.CSharp.CodegenConfig;

/// <summary>
/// 決まった行：インメモリの見本の文字列と、値オブジェクトの幅（GUID を採番する文字列の主キー・幅の違う列で共有する値オブジェクト）
/// </summary>
/// <remarks>
/// 見本の値は値オブジェクトの <c>Create</c> の検証を通るので、幅に収まらない値を作ると既定の登録が起動時に例外になる。
/// 生成の診断はエラー 0 のままなので、実行して確かめる。
/// </remarks>
internal static partial class CodegenCases
{
    private static IReadOnlyList<ScenarioRow<CodegenCase>> SampleKeyRows() =>
        [
            SampleKey_Row(
                "probe-inmemory-seed-guidkey-widths",
                "GUID を採番する文字列の主キーの見本は、幅が 36 未満なら幅に収まる文字列、36 以上と指定なしは GUID。子・孫・NULL 許容の外部キー・一意制約の列も親と同じ値を指す。幅の違う主キーが値オブジェクトを共有する組は、36 未満なら列の幅にも収まる",
                SampleKey_GuidKeyDiagram,
                guidKey: true,
                new(StringComparer.Ordinal)
                {
                    ["W1Entity.CodeA"] = "1|2|3",
                    ["W20Entity.CodeB"] = "CODE_B-001|CODE_B-002|CODE_B-003",
                    ["W35Entity.CodeC"] = "CODE_C-001|CODE_C-002|CODE_C-003",
                    ["W36Entity.CodeD"] = SampleKey_Guids,
                    ["W50Entity.CodeE"] = SampleKey_Guids,
                    ["WMaxEntity.CodeF"] = SampleKey_Guids,
                    ["ChildEntity.CodeB"] = "CODE_B-001|CODE_B-002|CODE_B-003",
                    ["ChildEntity.CodeD"] = SampleKey_Guids,
                    ["GrandchildEntity.CodeB"] = "|CODE_B-001|CODE_B-002",
                    ["Key20FirstEntity.PairA"] = "PAIR_A-001|PAIR_A-002|PAIR_A-003",
                    ["Key3SecondEntity.PairA"] = "PA1|PA2|PA3",
                    ["Key3FirstEntity.PairB"] = "PA1|PA2|PA3",
                    ["Key20SecondEntity.PairB"] = "PA1|PA2|PA3",
                    ["Key36FirstEntity.PairC"] = SampleKey_Guids,
                    ["Key3ThirdEntity.PairC"] = SampleKey_Guids,
                }
            ),
            SampleKey_Row(
                "probe-inmemory-seed-shared-value-object-widths",
                "幅の違う列が同じ値オブジェクトを共有しても、見本の文字列は値オブジェクトの幅と列の幅の両方に収まる（表の並びに依らない）",
                SampleKey_SharedDiagram,
                guidKey: false,
                new(StringComparer.Ordinal)
                {
                    ["NarrowFirstEntity.TagCode"] = "TA1|TA2|TA3",
                    ["WideSecondEntity.TagCode"] = "TA1|TA2|TA3",
                    ["WideFirstEntity.LotCode"] = "LOT_CODE-001|LOT_CODE-002|LOT_CODE-003",
                    ["NarrowSecondEntity.LotCode"] = "LO1|LO2|LO3",
                    ["UnlimitedThirdEntity.TagCode"] = "TA1|TA2|TA3",
                    ["UnlimitedFirstEntity.BinCode"] = "BIN_CODE-001|BIN_CODE-002|BIN_CODE-003",
                    ["LimitedSecondEntity.BinCode"] = "BI1|BI2|BI3",
                }
            ),
        ];

    private const string SampleKey_Guids =
        "00000000-0000-0000-0000-000000000001|00000000-0000-0000-0000-000000000002|00000000-0000-0000-0000-000000000003";

    private static ScenarioRow<CodegenCase> SampleKey_Row(
        string id,
        string description,
        Func<ErDiagram> diagram,
        bool guidKey,
        Dictionary<string, string> expected
    ) =>
        new(
            id,
            null,
            description,
            new CodegenCase(
                diagram,
                ExecutionInMemoryOptions(valueObjects: true) with
                {
                    UseGuidKeyForStringPrimaryKey = guidKey,
                },
                DialectNames.SqlServer,
                DiagnosticExpectation.Contains(),
                Probes: [CodegenProbe.InMemorySeed],
                Exec: [SampleKey_Values(expected)]
            )
        );

    /// <summary>シードした列の値（値オブジェクトは中身・null は空）が、序数の順に並べて期待と一致するか</summary>
    private static ExecCheck SampleKey_Values(IReadOnlyDictionary<string, string> expected) =>
        new(
            "inmemory-seed-sample-key-values",
            assembly =>
            {
                var problems = new List<string>();
                var storeType = ProbeKit.Type(assembly, "InMemoryDataStore");
                var store = ProbeKit.Create(storeType);
                ProbeKit.CallStatic(ProbeKit.Type(assembly, "InMemorySampleData"), "Seed", store);

                foreach (var (target, values) in expected)
                {
                    var parts = target.Split('.');
                    var rows = (IEnumerable)
                        storeType
                            .GetMethod("Snapshot")!
                            .MakeGenericMethod(ProbeKit.Type(assembly, parts[0]))
                            .Invoke(store, null)!;
                    var found = string.Join(
                        '|',
                        rows.Cast<object>()
                            .Select(row => ProbeKit.Get(row, parts[1]))
                            .Select(value =>
                                value is null ? "" : (string)ProbeKit.Get(value, "Value")!
                            )
                            .Order(StringComparer.Ordinal)
                    );

                    if (found != values)
                    {
                        problems.Add($"{target} の見本が {found}（期待 {values}）");
                    }
                }

                return problems;
            }
        );

    /// <summary>幅 1・20・35・36・50・指定なしの文字列の主キーと、幅 20・36 の主キーを指す子・孫、幅の違う主キーが値オブジェクトを共有する組の図</summary>
    private static ErDiagram SampleKey_GuidKeyDiagram()
    {
        Entity Table(string name, params Column[] columns) =>
            new() { TableName = name, Columns = [.. columns] };

        var codeB = ExecutionColumn("code_b", "nvarchar(20)", key: true);
        var codeD = ExecutionColumn("code_d", "nvarchar(36)", key: true);
        var w20 = Table("w20", codeB);
        var w36 = Table("w36", codeD);
        var childKey = ExecutionColumn("child_no", "int", key: true);
        var childB = ExecutionColumn("code_b", "nvarchar(20)");
        var childD = ExecutionColumn("code_d", "nvarchar(36)");
        var child = Table("child", childKey, childB, childD);
        child.UniqueConstraints.Add(new UniqueConstraint { ColumnIds = { childB.Id } });
        child.UniqueConstraints.Add(new UniqueConstraint { ColumnIds = { childD.Id } });
        var grandchildKey = ExecutionColumn("grandchild_no", "int", key: true);
        var grandchildB = ExecutionColumn("code_b", "nvarchar(20)", nullable: true);
        var grandchild = Table("grandchild", grandchildKey, grandchildB);

        return new ErDiagram
        {
            TargetDbms = DialectNames.SqlServer,
            Entities =
            [
                Table("w1", ExecutionColumn("code_a", "nvarchar(1)", key: true)),
                w20,
                Table("w35", ExecutionColumn("code_c", "nvarchar(35)", key: true)),
                w36,
                Table("w50", ExecutionColumn("code_e", "nvarchar(50)", key: true)),
                Table("w_max", ExecutionColumn("code_f", "nvarchar(max)", key: true)),
                child,
                grandchild,
                Table("key20_first", ExecutionColumn("pair_a", "nvarchar(20)", key: true)),
                Table("key3_second", ExecutionColumn("pair_a", "nvarchar(3)", key: true)),
                Table("key3_first", ExecutionColumn("pair_b", "nvarchar(3)", key: true)),
                Table("key20_second", ExecutionColumn("pair_b", "nvarchar(20)", key: true)),
                Table("key36_first", ExecutionColumn("pair_c", "nvarchar(36)", key: true)),
                Table("key3_third", ExecutionColumn("pair_c", "nvarchar(3)", key: true)),
            ],
            Relationships =
            [
                ExecutionReference(w20, codeB, child, childB),
                ExecutionReference(w36, codeD, child, childD),
                ExecutionReference(child, childB, grandchild, grandchildB),
            ],
        };
    }

    /// <summary>同じ名前の列が、狭い列・広い列・幅の指定の無い列のどれかから始まる組で値オブジェクトを共有する図</summary>
    private static ErDiagram SampleKey_SharedDiagram()
    {
        static Entity Table(string name, string column, string type) =>
            new() { TableName = name, Columns = [ExecutionColumn(column, type, key: true)] };

        return new ErDiagram
        {
            TargetDbms = DialectNames.SqlServer,
            Entities =
            [
                Table("narrow_first", "tag_code", "nvarchar(3)"),
                Table("wide_second", "tag_code", "nvarchar(36)"),
                Table("wide_first", "lot_code", "nvarchar(36)"),
                Table("narrow_second", "lot_code", "nvarchar(3)"),
                Table("unlimited_third", "tag_code", "nvarchar(max)"),
                Table("unlimited_first", "bin_code", "nvarchar(max)"),
                Table("limited_second", "bin_code", "nvarchar(3)"),
            ],
        };
    }
}
