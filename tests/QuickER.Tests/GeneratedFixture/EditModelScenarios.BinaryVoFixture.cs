using System.Collections;
using System.Collections.Generic;
using System.Linq;
using InputSlotArmProbe = QuickER.Tests.GeneratedFixture.InputSlotArmProbe;
using ValidationHookRule = QuickER.Tests.GeneratedFixture.ValidationHookRule;

// 生成フィクスチャ自身の namespace に置く＝RowState などが他フィクスチャの同名型と曖昧にならないようにする
namespace QuickER.Tests.GeneratedBinaryVoFixture;

/// <summary>
/// em-input-slot-arm の値オブジェクト＋バイナリの腕の探針（<c>BinaryVoFixture.g.cs</c> の <see cref="VaultItemEditModel"/>）。
/// 表を持つフィクスチャ（Generated・InMemory・Query）にはこの腕の列が無いので、行は GeneratedFixture の表に置き、探針だけをここで作る
/// </summary>
internal static class VaultItemInputSlotProbes
{
    /// <summary>読み込んだ VaultItemEditModel（全列に値あり）を作る</summary>
    private static VaultItemEditModel BuildLoaded()
    {
        var entity = new VaultItemEntity
        {
            ItemId = ItemIdValue.Create(1),
            Label = LabelValue.Create("label"),
            Seal = SealValue.Create([0x01, 0x02]),
            NoteBlob = NoteBlobValue.Create([0x03]),
        };
        entity.MarkUnchanged();
        return new VaultItemMapper().CreateEditModel(entity);
    }

    /// <summary>プロパティの GetErrors</summary>
    private static List<string> ErrorsOf(VaultItemEditModel model, string binding) =>
        ((IEnumerable)model.GetErrors(binding)).Cast<string>().ToList();

    /// <summary>BindingSeal（値オブジェクト＋バイナリ・NOT NULL）の探針</summary>
    internal static InputSlotArmProbe Seal()
    {
        const string binding = nameof(VaultItemEditModel.BindingSeal);
        var model = BuildLoaded();

        return new(
            binding,
            text => model.BindingSeal = text,
            rules => model.ValidationHookRules = rules,
            () => model.Validate(),
            () => ErrorsOf(model, binding),
            () => model.HasErrors,
            text =>
            {
                var fresh = BuildLoaded();
                fresh.BindingSeal = text;
                return ErrorsOf(fresh, binding);
            }
        );
    }
}

/// <summary>
/// <see cref="VaultItemEditModel"/> のテスト用の OnValidate（em-input-slot-arm）。規則はインスタンスに持ち（表の行は並列に流れる）、
/// 既定の空の規則ではフックは何もしないので、ほかのテストの振る舞いは変わらない
/// </summary>
public sealed partial class VaultItemEditModel
{
    /// <summary>OnValidate が当てる規則（既定は空）</summary>
    internal IReadOnlyList<ValidationHookRule> ValidationHookRules { get; set; } = [];

    partial void OnValidate()
    {
        foreach (var rule in ValidationHookRules)
        {
            if (rule.Clear)
            {
                ClearValidationError(rule.BindingName);
            }
            else
            {
                SetValidationError(rule.BindingName, rule.Message);
            }
        }
    }
}

/// <summary>
/// <c>BinaryVoFixture.g.cs</c> の EditModel の決まった形のシナリオを確かめるテストクラス（DB 不要・CI 常時実行）
/// </summary>
/// <remarks>
/// 表は em-view-only（画面専用の項目の参加と不参加）の 1 つ。行は <see cref="EditModelScenarioRows"/> にある。
/// </remarks>
public sealed class EditModelScenarioTests
{
    /// <summary>em-view-only の行の Id</summary>
    public static Xunit.TheoryData<string> ViewOnlyIds => EditModelScenarioRows.ViewOnlys.Ids();

    [Xunit.Theory(
        DisplayName = "[EM] 画面専用の項目は必須・入力の戻し・行の編集に参加し、保存先の値・読み戻し・昇格・Mapper の読み込みに参加しない"
    )]
    [Xunit.MemberData(nameof(ViewOnlyIds))]
    public void ViewOnly(string id) => EditModelScenarioRows.ViewOnlys[id].Input.Run();

    /// <summary>em-helper-parity（値オブジェクトの変換）の行の Id</summary>
    public static Xunit.TheoryData<string> HelperParityIds =>
        EditModelScenarioRows.HelperParities.Ids();

    [Xunit.Theory(
        DisplayName = "[EM] setter の助けは同じ列の生成の setter と同じ結果を作る（値オブジェクトの変換）"
    )]
    [Xunit.MemberData(nameof(HelperParityIds))]
    public void HelperParity(string id) =>
        QuickER.Tests.GeneratedFixture.EditModelHelperParity.Run(
            EditModelScenarioRows.HelperParities[id].Input
        );
}
