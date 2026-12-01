using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AwesomeAssertions;
using Xunit;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>
/// 生成 EditModel・Mapper（<c>GeneratedFixture.g.cs</c>）と固定 infra の書式ヘルパーのうち、
/// 同じ関数・同じ準備で入力と期待だけが違うものを、決まった形のシナリオの表で確かめる（DB 不要・CI 常時実行）。
/// </summary>
/// <remarks>
/// <para>
/// 表は 7 つ＝em-format（<see cref="EditModelInputFormat"/> の書式・カルチャ×型の場合）・em-blank（名前欄の空白のみ・null 入力）・
/// em-range（RemoveRange の範囲外指定）・em-removed（Remove→（Clear）→Add した要素の保存グラフ）・
/// em-mapper-null（NULL の列のロードと往復）・em-mapper-removed（削除済み要素の includeRemoved の両分岐）・
/// em-sibling（削除マークした行の除外）。行は <see cref="EditModelScenarioRows"/> にある。
/// </para>
/// <para>
/// 手の並びや表明の形がメソッドごとに違う手順のシナリオは、元のクラス（<see cref="EditModelLifecycleTests"/> など）に残している。
/// </para>
/// </remarks>
public sealed class EditModelScenarioTests
{
    /// <summary>em-format の行の Id</summary>
    public static TheoryData<string> FormatIds => EditModelScenarioRows.Formats.Ids();

    /// <summary>em-blank の行の Id</summary>
    public static TheoryData<string> BlankIds => EditModelScenarioRows.Blanks.Ids();

    /// <summary>em-range の行の Id</summary>
    public static TheoryData<string> RangeIds => EditModelScenarioRows.Ranges.Ids();

    /// <summary>em-removed の行の Id</summary>
    public static TheoryData<string> RemovedIds => EditModelScenarioRows.Removeds.Ids();

    /// <summary>em-mapper-null の行の Id</summary>
    public static TheoryData<string> MapperNullIds => EditModelScenarioRows.MapperNulls.Ids();

    /// <summary>em-mapper-removed の行の Id</summary>
    public static TheoryData<string> MapperRemovedIds => EditModelScenarioRows.MapperRemoveds.Ids();

    /// <summary>em-sibling の行の Id</summary>
    public static TheoryData<string> SiblingIds => EditModelScenarioRows.Siblings.Ids();

    [Theory(DisplayName = "[EM] 入力欄の表示文字列が既定書式・往復の規則を守る")]
    [MemberData(nameof(FormatIds))]
    public void Format(string id)
    {
        var input = EditModelScenarioRows.Formats[id].Input;

        // 行のカルチャを現在カルチャにする（インバリアントは空文字で指す）。期待も同じカルチャの中で作る
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = string.IsNullOrEmpty(input.Culture)
            ? CultureInfo.InvariantCulture
            : CultureInfo.GetCultureInfo(input.Culture);

        try
        {
            var text = input.Format();

            if (input.ExpectedText is { } expectedText)
            {
                text.Should().Be(expectedText());
            }

            if (input.MustContain is { } mustContain)
            {
                text.Should().Contain(mustContain);
            }

            if (input.MustNotContain is { } mustNotContain)
            {
                text.Should().NotContain(mustNotContain);
            }

            if (input.Parse is { } parse)
            {
                // TryParse の成否（失敗は null）と、比べる形へ写した値
                var parsed = parse(text);
                parsed.Should().NotBeNull(text);
                parsed.Should().Be(input.ExpectedParsed!(), text);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory(
        DisplayName = "[EM] 名前欄の空白のみ・null の入力は確定値を null にしてエラーを出さない"
    )]
    [MemberData(nameof(BlankIds))]
    public void Blank(string id)
    {
        var input = EditModelScenarioRows.Blanks[id].Input;

        var model = new CustomerEditModel { BindingName = "abc" };

        if (input.CheckNameSetBefore)
        {
            model.Name.Should().NotBeNull();
        }

        model.BindingName = input.Input!;

        model.BindingName.Should().Be(input.ExpectedBinding);
        model.Name.Should().BeNull();
        model.HasErrors.Should().BeFalse();
    }

    [Theory(DisplayName = "[EM] RemoveRange の範囲外指定は ArgumentOutOfRangeException で断る")]
    [MemberData(nameof(RangeIds))]
    public void Range(string id)
    {
        var input = EditModelScenarioRows.Ranges[id].Input;

        var col = input.Setup();
        var act = () => col.RemoveRange(input.Index, input.Count);

        var thrown = act.Should().Throw<ArgumentOutOfRangeException>();

        if (input.ExpectedParamName is { } paramName)
        {
            thrown.Which.ParamName.Should().Be(paramName);
        }

        if (input.ExpectedCountAfter is { } countAfter)
        {
            col.Should().HaveCount(countAfter);
        }

        if (input.CheckRemovedItemsEmpty)
        {
            col.RemovedItems.Should().BeEmpty();
        }
    }

    [Theory(DisplayName = "[EM] 削除して戻した要素は保存対象（includeRemoved）の削除分に現れない")]
    [MemberData(nameof(RemovedIds))]
    public void Removed(string id)
    {
        var input = EditModelScenarioRows.Removeds[id].Input;

        var customer = EditModelLifecycleTests.LoadedCustomer(orderCount: 2);
        var order = customer.Orders[0];

        customer.Orders.Remove(order);

        if (input.ClearBetween)
        {
            customer.Orders.Clear();
        }

        customer.Orders.Add(order);

        var entity = new CustomerMapper().CreateEntity(customer, includeRemoved: true);

        entity.Orders.Should().HaveCount(input.ExpectedCount);
        entity.Orders.Should().NotContain(o => o.RowState == RowState.Removed);
    }

    [Theory(DisplayName = "[EM] NULL の列は null のまま往復し、表示文字列は空になる")]
    [MemberData(nameof(MapperNullIds))]
    public void MapperNull(string id)
    {
        var input = EditModelScenarioRows.MapperNulls[id].Input;

        var mapper = new OrderMapper();

        var em = mapper.CreateEditModel(MapperRoundTripTests.BuildOrder(1));

        input.Confirmed(em).Should().BeNull();
        input.Binding(em).Should().BeEmpty();
        input.Rebuilt(mapper.CreateEntity(em, includeRemoved: false)).Should().BeNull();
    }

    [Theory(DisplayName = "[EM] 削除済み要素を includeRemoved で除外／包含する")]
    [MemberData(nameof(MapperRemovedIds))]
    public void MapperRemoved(string id)
    {
        var input = EditModelScenarioRows.MapperRemoveds[id].Input;

        // 準備は 1 回だけ（同じ EditModel から両分岐を作る）
        var create = input.Prepare();

        create(false).Should().HaveCount(1);

        var withRemoved = create(true);
        withRemoved.Should().HaveCount(2);
        withRemoved.Should().Contain(RowState.Removed);
    }

    [Theory(DisplayName = "[EM] 削除マークした行は重複検証でも変換エラーでも検証から外れる")]
    [MemberData(nameof(SiblingIds))]
    public void Sibling(string id)
    {
        var input = EditModelScenarioRows.Siblings[id].Input;

        // 元のコレクション初期化子と同じく Add で 1 行ずつ入れる
        var collection = new EditModelCollection<CustomerProfileEditModel>();

        foreach (var (profileId, customerId, bio) in input.Profiles)
        {
            collection.Add(EditModelRemovedValidationTests.NewProfile(profileId, customerId, bio));
        }

        if (input.BrokenProfileId is { } broken)
        {
            collection[1].BindingProfileId = broken;
        }

        collection.Validate().Should().BeFalse();

        collection[1].MarkRemoved();

        collection.Validate().Should().BeTrue();
    }

    /// <summary>em-sibling-comparer の行の Id</summary>
    public static TheoryData<string> SiblingComparerIds =>
        EditModelScenarioRows.SiblingComparers.Ids();

    [Theory(
        DisplayName = "[EM] EditModel の上書きが返す比較子で値オブジェクトの列の重複を判定する"
    )]
    [MemberData(nameof(SiblingComparerIds))]
    public void SiblingComparer(string id)
    {
        var input = EditModelScenarioRows.SiblingComparers[id].Input;

        // 全体の比較子は変えない（上書きはインスタンスごとなので、並列のほかのテストを汚さない）
        var models = input
            .Profiles.Select(profile =>
            {
                var model = EditModelRemovedValidationTests.NewProfile(
                    profile.ProfileId,
                    profile.CustomerId,
                    profile.Bio
                );
                model.UniquenessComparerSelector = input.PerModel;
                return model;
            })
            .ToList();

        EditModelUniquenessValidator.Validate(models);

        for (var i = 0; i < models.Count; i++)
        {
            ((IEnumerable)models[i].GetErrors(nameof(CustomerProfileEditModel.BindingBio)))
                .Cast<string>()
                .Should()
                .HaveCount(input.ExpectedBioErrors[i], $"{i} 行目の BindingBio の重複エラーの件数");
        }
    }

    /// <summary>em-input-slot の行の Id</summary>
    public static TheoryData<string> InputSlotIds => EditModelScenarioRows.InputSlots.Ids();

    /// <summary>em-input-slot-arm の行の Id</summary>
    public static TheoryData<string> InputSlotArmIds => EditModelScenarioRows.InputSlotArms.Ids();

    [Theory(
        DisplayName = "[EM] 入力のエラーはチェックごとの枠に入り、OnValidate は自分の枠だけを付け外しする"
    )]
    [MemberData(nameof(InputSlotIds))]
    public void InputSlot(string id)
    {
        var input = EditModelScenarioRows.InputSlots[id].Input;

        var model = input.Setup();
        var changed = new Dictionary<string, int>(StringComparer.Ordinal);

        for (var i = 0; i < input.Steps.Count; i++)
        {
            if (i == input.Steps.Count - 1)
            {
                // 最後の手で鳴った ErrorsChanged だけを数える
                model.ErrorsChanged += (_, e) =>
                    changed[e.PropertyName ?? string.Empty] =
                        changed.GetValueOrDefault(e.PropertyName ?? string.Empty) + 1;
            }

            input.Steps[i](model);
        }

        if (input.ExpectedLastValidate is { } lastValidate)
        {
            model.LastValidate.Should().Be(lastValidate, "最後の Validate の戻り値");
        }

        foreach (var (binding, messages) in input.ExpectedErrors)
        {
            ((IEnumerable)model.GetErrors(binding))
                .Cast<string>()
                .Should()
                .Equal(
                    messages.Select(message => message.Resolve()),
                    $"{binding} のエラー（枠の順）"
                );
        }

        model.HasErrors.Should().Be(input.ExpectedHasErrors);

        if (input.ExpectedErrorsChanged is { } expectedChanged)
        {
            changed
                .GetValueOrDefault(expectedChanged.Binding)
                .Should()
                .Be(
                    expectedChanged.Count,
                    $"最後の手で {expectedChanged.Binding} に鳴った ErrorsChanged"
                );
        }

        if (input.ExpectedCollected is { } collected)
        {
            model
                .CollectErrors(includeChildren: false)
                .Where(error => error.Property == collected.Binding)
                .Select(error => error.Message)
                .Should()
                .Equal(
                    collected.Messages.Select(message => message.Resolve()),
                    "CollectErrors の順"
                );
        }
    }

    [Theory(
        DisplayName = "[EM] セッターの各腕は変換の枠だけを付け外しし、OnValidate の枠の付け外しは変換エラーを消さない"
    )]
    [MemberData(nameof(InputSlotArmIds))]
    public void InputSlotArm(string id) =>
        EditModelInputSlotArms.Run(EditModelScenarioRows.InputSlotArms[id].Input);
}

/// <summary>
/// テスト用の OnValidate が行うこと＝1 つのバインディングのプロパティへフックの枠のエラーを付ける（<see cref="Message"/> が null なら外す）か、外す口を呼ぶ。
/// </summary>
/// <param name="BindingName">エラーを付け外しするバインディングのプロパティ名</param>
/// <param name="Message">付ける文言（null は外す＝<c>cond ? "…" : null</c> の書き方）</param>
/// <param name="Clear">外す口（Message を見ない）を呼ぶか</param>
internal sealed record ValidationHookRule(string BindingName, string? Message, bool Clear)
{
    /// <summary>フックの枠に文言を付ける（null は外す）</summary>
    public static ValidationHookRule Set(string bindingName, string? message) =>
        new(bindingName, message, Clear: false);

    /// <summary>外す口でフックの枠を外す</summary>
    public static ValidationHookRule Remove(string bindingName) =>
        new(bindingName, null, Clear: true);
}

/// <summary>em-input-slot の期待の文言（照合の時点で作る）</summary>
/// <param name="Resolve">文言を作る</param>
internal sealed record ExpectedInputError(Func<string> Resolve);

/// <summary>em-input-slot の行の入力</summary>
/// <param name="Setup">EditModel（読み込んだ行か新しい行）</param>
/// <param name="Steps">順に当てる手（入力・フックの規則の差し替え・Validate・RevertInput・重複エラーの登録）</param>
/// <param name="ExpectedLastValidate">最後の Validate の戻り値。null は照合しない</param>
/// <param name="ExpectedErrors">プロパティごとの GetErrors の文言の並び（完全一致）</param>
/// <param name="ExpectedHasErrors">最後の HasErrors</param>
/// <param name="ExpectedErrorsChanged">最後の手でそのプロパティに鳴った ErrorsChanged の回数。null は照合しない</param>
/// <param name="ExpectedCollected">CollectErrors のそのプロパティの文言の並び。null は照合しない</param>
internal sealed record EditModelInputSlotCase(
    Func<CustomerEditModel> Setup,
    IReadOnlyList<Action<CustomerEditModel>> Steps,
    bool? ExpectedLastValidate,
    IReadOnlyList<(string Binding, IReadOnlyList<ExpectedInputError> Messages)> ExpectedErrors,
    bool ExpectedHasErrors,
    (string Binding, int Count)? ExpectedErrorsChanged,
    (string Binding, IReadOnlyList<ExpectedInputError> Messages)? ExpectedCollected
);

/// <summary>em-input-slot-arm の行の入力（フィクスチャをまたいで同じ手順を流す）</summary>
/// <param name="Create">読み込んだ EditModel を 1 つ作り、その操作をまとめた探針を返す</param>
/// <param name="BadInput">変換できない入力（変換エラーを持たない腕は null）</param>
/// <param name="GoodInput">確定できる入力（読み込んだ値と違うもの＝セッターの本体が走る）</param>
internal sealed record EditModelInputSlotArmCase(
    Func<InputSlotArmProbe> Create,
    string? BadInput,
    string GoodInput
);

/// <summary>em-input-slot-arm の手順が 1 つの EditModel を操作する口</summary>
/// <param name="BindingName">対象のバインディングのプロパティ名</param>
/// <param name="Set">バインディングへ入力する</param>
/// <param name="SetHook">テスト用の OnValidate が当てる規則を差し替える</param>
/// <param name="Validate">Validate を呼ぶ</param>
/// <param name="Errors">対象のプロパティの GetErrors</param>
/// <param name="HasErrors">HasErrors</param>
/// <param name="ErrorsOfInputAlone">新しく読み込んだ EditModel へその入力だけを入れたときの、対象のプロパティの GetErrors（変換エラーの文言の基準）</param>
internal sealed record InputSlotArmProbe(
    string BindingName,
    Action<string> Set,
    Action<IReadOnlyList<ValidationHookRule>> SetHook,
    Func<bool> Validate,
    Func<IReadOnlyList<string>> Errors,
    Func<bool> HasErrors,
    Func<string, IReadOnlyList<string>> ErrorsOfInputAlone
);

/// <summary>
/// em-input-slot-arm の手順（GeneratedFixture の値オブジェクトの腕と InMemoryFixture の値オブジェクトでない腕が共有する）。
/// </summary>
/// <remarks>
/// 生成のバインディングのセッターは型ごとの腕（値オブジェクト＋解析・値オブジェクト・解析・バイナリ・文字列ほか）に分かれ、
/// どの腕も変換の枠だけを付け外しする。手順は、確定できる入力がフックの枠を外さないことと、変換できない入力の変換エラーを
/// フックの枠の付け外しが消さず上書きもしないことを、腕ごとに同じ形で見る。
/// </remarks>
internal static class EditModelInputSlotArms
{
    /// <summary>フックの枠に付ける文言</summary>
    internal const string HookMessage = "hook-error";

    /// <summary>手順を流す。</summary>
    internal static void Run(EditModelInputSlotArmCase input)
    {
        var probe = input.Create();
        var binding = probe.BindingName;

        // フックの枠に付け、確定できる入力を入れてもフックの枠は残る（次の Validate はフックが決める）
        probe.SetHook([ValidationHookRule.Set(binding, HookMessage)]);
        probe.Validate().Should().BeFalse();
        probe.Errors().Should().Equal([HookMessage], "フックが付けたエラー");

        probe.Set(input.GoodInput);
        probe.Errors().Should().Equal([HookMessage], "確定できる入力はフックの枠を外さない");

        if (input.BadInput is not { } bad)
        {
            return;
        }

        var conversion = probe
            .ErrorsOfInputAlone(bad)
            .Should()
            .ContainSingle("変換できない入力だけを入れた EditModel の変換エラー")
            .Subject;

        // フックが外しても変換エラーは残り、Validate は false のまま（古い確定値を保存させない）
        probe.Set(bad);
        probe.SetHook([ValidationHookRule.Remove(binding)]);
        probe.Validate().Should().BeFalse("変換エラーが残る");
        probe.Errors().Should().Equal([conversion], "フックの外しは変換エラーを消さない");
        probe.HasErrors().Should().BeTrue();

        // フックが付けても変換エラーの文言は残る（上書きしない）
        probe.SetHook([ValidationHookRule.Set(binding, HookMessage)]);
        probe.Validate().Should().BeFalse();
        probe.Errors().Should().Equal([conversion, HookMessage], "変換 → フックの順に両方");

        // 確定できる入力は変換の枠だけを外す
        probe.Set(input.GoodInput);
        probe.Errors().Should().Equal([HookMessage], "確定できる入力は変換の枠だけを外す");
    }
}

/// <summary>
/// <see cref="CustomerEditModel"/> のテスト用の OnValidate（em-input-slot・em-input-slot-arm）。規則はインスタンスに持ち（表の行は並列に流れる）、
/// 既定の空の規則ではフックは何もしないので、ほかのテストの振る舞いは変わらない。
/// </summary>
public sealed partial class CustomerEditModel
{
    /// <summary>OnValidate が当てる規則（既定は空）</summary>
    internal IReadOnlyList<ValidationHookRule> ValidationHookRules { get; set; } = [];

    /// <summary>行の手が最後に呼んだ Validate の戻り値</summary>
    internal bool? LastValidate { get; set; }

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

/// <summary>em-format の行の入力</summary>
/// <param name="Culture">現在カルチャにするカルチャの名前（空文字＝インバリアント）</param>
/// <param name="Format">書式ヘルパーの呼び出し</param>
/// <param name="ExpectedText">完全一致の期待（行のカルチャの中で作る）。null は照合しない</param>
/// <param name="MustContain">含むべき文字列。null は照合しない</param>
/// <param name="MustNotContain">含まないべき文字列。null は照合しない</param>
/// <param name="Parse">表示文字列をバインド setter と同じパースへ通し、比べる形へ写す（失敗は null）。null は照合しない</param>
/// <param name="ExpectedParsed">パースした値の期待（<paramref name="Parse"/> と同じ形）</param>
internal sealed record EditModelFormatCase(
    string Culture,
    Func<string> Format,
    Func<string>? ExpectedText,
    string? MustContain,
    string? MustNotContain,
    Func<string, string?>? Parse,
    Func<string>? ExpectedParsed
);

/// <summary>em-blank の行の入力</summary>
/// <param name="Input">名前欄へ入れる文字列</param>
/// <param name="ExpectedBinding">入力後の名前欄の文字列</param>
/// <param name="CheckNameSetBefore">入力前に確定値が入っていることを確かめるか</param>
internal sealed record EditModelBlankNameCase(
    string? Input,
    string? ExpectedBinding,
    bool CheckNameSetBefore
);

/// <summary>em-range の行の入力</summary>
/// <param name="Setup">RemoveRange を呼ぶ前のコレクション</param>
/// <param name="Index">RemoveRange の index</param>
/// <param name="Count">RemoveRange の count</param>
/// <param name="ExpectedParamName">例外の ParamName。null は照合しない</param>
/// <param name="ExpectedCountAfter">例外の後の件数。null は照合しない</param>
/// <param name="CheckRemovedItemsEmpty">例外の後に削除追跡が空であることを確かめるか</param>
internal sealed record EditModelRemoveRangeCase(
    Func<EditModelCollection<OrderEditModel>> Setup,
    int Index,
    int Count,
    string? ExpectedParamName,
    int? ExpectedCountAfter,
    bool CheckRemovedItemsEmpty
);

/// <summary>em-removed の行の入力</summary>
/// <param name="ClearBetween">Remove と Add の間に Clear をはさむか</param>
/// <param name="ExpectedCount">保存用のグラフの注文の件数</param>
internal sealed record EditModelRemoveAddCase(bool ClearBetween, int ExpectedCount);

/// <summary>em-mapper-null の行の入力</summary>
/// <param name="Confirmed">EditModel の確定値</param>
/// <param name="Binding">EditModel の表示文字列</param>
/// <param name="Rebuilt">EditModel から作り直したエンティティの値</param>
internal sealed record EditModelMapperNullCase(
    Func<OrderEditModel, object?> Confirmed,
    Func<OrderEditModel, string> Binding,
    Func<OrderEntity, object?> Rebuilt
);

/// <summary>em-mapper-removed の行の入力</summary>
/// <param name="Prepare">削除済み要素を持つ EditModel を準備し、includeRemoved を受けて結果の要素の RowState を返す関数を作る</param>
internal sealed record EditModelMapperRemovedCase(
    Func<Func<bool, IReadOnlyList<RowState>>> Prepare
);

/// <summary>em-sibling-comparer の行の入力</summary>
/// <param name="Profiles">比べる顧客プロフィール</param>
/// <param name="PerModel">EditModel の上書きが返す比較子の選び方。null は上書きしない（全体の既定へ任せる）</param>
/// <param name="ExpectedBioErrors">行ごとの Bio の欄の重複エラーの件数（複合制約の判定）</param>
internal sealed record EditModelProfileComparerCase(
    (int ProfileId, int CustomerId, string Bio)[] Profiles,
    Func<EditModelUniquenessConstraint, int, IEqualityComparer<object?>?>? PerModel,
    int[] ExpectedBioErrors
);

/// <summary>
/// <see cref="CustomerProfileEditModel"/> の比較子の上書き（テスト用）。選び方を持たない既定では基底（全体の比較子）へ任せるので、
/// ほかのテストの振る舞いは変わらない。
/// </summary>
public sealed partial class CustomerProfileEditModel
{
    /// <summary>上書きが返す比較子の選び方（null は基底へ任せる）</summary>
    internal Func<
        EditModelUniquenessConstraint,
        int,
        IEqualityComparer<object?>?
    >? UniquenessComparerSelector { get; set; }

    /// <inheritdoc />
    protected override IEqualityComparer<object?>? GetUniquenessValueComparer(
        EditModelUniquenessConstraint constraint,
        int memberIndex
    ) =>
        UniquenessComparerSelector is { } select
            ? select(constraint, memberIndex)
            : base.GetUniquenessValueComparer(constraint, memberIndex);
}

/// <summary>em-sibling の行の入力</summary>
/// <param name="Profiles">コレクションへ入れる顧客プロフィール（Unchanged）</param>
/// <param name="BrokenProfileId">2 行目の ProfileId 欄へ入れる変換できない入力。null は入れない</param>
internal sealed record EditModelRemovedSkipCase(
    (int ProfileId, int CustomerId, string Bio)[] Profiles,
    string? BrokenProfileId
);
