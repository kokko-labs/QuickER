using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using AwesomeAssertions.Execution;
using Xunit;

// 生成フィクスチャ自身の namespace に置く＝RowState / EditModelMessages が他フィクスチャの同名型と
// 曖昧にならないようにする（InMemoryFixtureDefinition.cs と同じ流儀）
namespace QuickER.Tests.GeneratedInMemoryFixture;

/// <summary>
/// VO 無効の EditModel（<c>InMemoryFixture.g.cs</c>）の空欄入力と削除行のうち、同じ関数・同じ準備で入力と期待だけが
/// 違うものを、決まった形のシナリオの表で確かめる（DB 不要・CI 常時実行）
/// </summary>
/// <remarks>
/// <para>
/// 表は 7 つ＝em-blank-null（NULL 許容列の空欄は確定値を null にする）・em-blank-required（非 NULL 列の空欄は必須エラー）・
/// em-blank-parse（解析できない入力は変換エラー）・em-removed-graph（削除行の保存グラフ）・
/// em-removed-accept（削除確定行の受理）・em-input-slot-arm（セッターの腕ごとの変換の枠）・
/// em-row-edit（行の編集中の印 IsEditing と、行の編集を打ち切る入口）。行は <see cref="EditModelScenarioRows"/> にある。
/// </para>
/// <para>
/// 固定する規則は「空欄は変換エラーにせず確定値を null にし、null を許すかは基底の必須チェックが決める」と、
/// 「削除行はキーだけが保存に参加し、受理で削除確定行はコレクションから外れる」。手順のシナリオは
/// <see cref="EditModelBlankInputTests"/> と <see cref="EditModelRemovedRowTests"/> に残している。
/// </para>
/// </remarks>
public sealed class EditModelScenarioTests
{
    /// <summary>em-blank-null の行の Id</summary>
    public static TheoryData<string> BlankNullIds => EditModelScenarioRows.BlankNulls.Ids();

    /// <summary>em-blank-required の行の Id</summary>
    public static TheoryData<string> BlankRequiredIds => EditModelScenarioRows.BlankRequireds.Ids();

    /// <summary>em-blank-parse の行の Id</summary>
    public static TheoryData<string> BlankParseIds => EditModelScenarioRows.BlankParses.Ids();

    /// <summary>em-removed-graph の行の Id</summary>
    public static TheoryData<string> RemovedGraphIds => EditModelScenarioRows.RemovedGraphs.Ids();

    /// <summary>em-removed-accept の行の Id</summary>
    public static TheoryData<string> RemovedAcceptIds => EditModelScenarioRows.RemovedAccepts.Ids();

    /// <summary>em-helper-parity（値オブジェクトでない変換）の行の Id</summary>
    public static TheoryData<string> HelperParityIds => EditModelScenarioRows.HelperParities.Ids();

    /// <summary>em-saved-single-rows の行の Id</summary>
    public static TheoryData<string> SavedSingleIds => EditModelScenarioRows.SavedSingles.Ids();

    [Theory(DisplayName = "[EM] 削除を保存した単一の子と、親の間を移した単一の子の決着")]
    [MemberData(nameof(SavedSingleIds))]
    public Task SavedSingle(string id) => EditModelScenarioRows.SavedSingles[id].Input.Run();

    [Theory(
        DisplayName = "[EM] setter の助けは同じ列の生成の setter と同じ結果を作る（値オブジェクトでない変換）"
    )]
    [MemberData(nameof(HelperParityIds))]
    public void HelperParity(string id) =>
        QuickER.Tests.GeneratedFixture.EditModelHelperParity.Run(
            EditModelScenarioRows.HelperParities[id].Input
        );

    [Theory(DisplayName = "[EM] NULL 許容列の空欄入力は確定値を null へ戻しエラーにしない")]
    [MemberData(nameof(BlankNullIds))]
    public void BlankNull(string id)
    {
        var input = EditModelScenarioRows.BlankNulls[id].Input;

        var model = EditModelScenarioRows.BuildLoadedModel();

        input.Set(model, string.Empty);

        input.Confirmed(model).Should().BeNull();
        model.GetErrors(input.BindingName).Cast<object>().Should().BeEmpty();
        model.Validate().Should().BeTrue();

        if (input.ExpectedRowState is { } rowState)
        {
            model.RowState.Should().Be(rowState);
        }
    }

    [Theory(DisplayName = "[EM] 非 NULL 列の空欄は必須エラーになり変換エラーにはならない")]
    [MemberData(nameof(BlankRequiredIds))]
    public void BlankRequired(string id)
    {
        var input = EditModelScenarioRows.BlankRequireds[id].Input;

        var model = input.Setup();
        input.Blank?.Invoke(model);

        input.Confirmed(model).Should().BeNull();
        model.Validate().Should().BeFalse();
        model
            .GetErrors(input.BindingName)
            .Cast<string>()
            .Should()
            .ContainSingle()
            .Which.Should()
            .Be(EditModelMessages.Required(input.PropertyName, input.PropertyName));

        if (input.ReEnter is { } reEnter)
        {
            // 値を入れ直せば必須エラーは基底が自分の分だけ取り下げる
            reEnter(model);
            model.Validate().Should().BeTrue();
            model.GetErrors(input.BindingName).Cast<object>().Should().BeEmpty();
        }
    }

    [Theory(DisplayName = "[EM] 解析できない入力は従来どおり変換エラーになり確定値を動かさない")]
    [MemberData(nameof(BlankParseIds))]
    public void BlankParse(string id)
    {
        var input = EditModelScenarioRows.BlankParses[id].Input;

        var model = EditModelScenarioRows.BuildLoadedModel();

        input.Set(model, input.BadInput);

        EditModelScenarioRows
            .RenderValue(input.Confirmed(model))
            .Should()
            .Be(input.ExpectedRetained, "変換に失敗した入力は確定値を動かさない");
        model
            .GetErrors(input.BindingName)
            .Cast<string>()
            .Should()
            .ContainSingle()
            .Which.Should()
            .Be(
                EditModelMessages.ParseFailed(
                    input.PropertyName,
                    input.PropertyName,
                    input.BadInput,
                    input.TypeName
                )
            );

        if (input.BlankAfter)
        {
            // 空欄は変換エラーを取り下げて null を確定する
            input.Set(model, string.Empty);
            input.Confirmed(model).Should().BeNull();
            model.GetErrors(input.BindingName).Cast<object>().Should().BeEmpty();
        }
    }

    [Theory(DisplayName = "[EM] 削除行の必須欄が空でも保存用のグラフ生成は失敗せずキーが載る")]
    [MemberData(nameof(RemovedGraphIds))]
    public void RemovedGraph(string id)
    {
        var input = EditModelScenarioRows.RemovedGraphs[id].Input;

        var model = EditModelRemovedRowTests.BuildLoadedModel();
        var row = model.Orders[0];

        // 必須列 Amount を空欄にしてから行を削除する（レビュー再現プローブと同じ手順）
        row.BindingAmount = string.Empty;
        input.Remove(model, row);

        model.Validate().Should().BeTrue("削除行は検証対象外");

        var entity = new CustomerMapper().CreateEntity(model, includeRemoved: true);

        var removed = entity.Orders.Should().ContainSingle().Subject;
        removed.RowState.Should().Be(RowState.Removed);
        removed.OrderId.Should().Be(100, "削除にはキーが要るため、キーは削除行でも必ず載る");
    }

    [Theory(
        DisplayName = "[EM] 受理は削除確定行をコレクションから外し Removed のまま追跡にも残さない"
    )]
    [MemberData(nameof(RemovedAcceptIds))]
    public void RemovedAccept(string id)
    {
        var input = EditModelScenarioRows.RemovedAccepts[id].Input;

        var model = EditModelRemovedRowTests.BuildLoadedModel();
        var row = model.Orders[0];

        row.MarkRemoved();
        new CustomerMapper().CreateEntity(model, includeRemoved: true);
        input.Accept(model);

        model.Orders.Should().NotContain(row, "削除が確定した行を通常行として画面に残さない");
        row.RowState.Should()
            .Be(RowState.Removed, "外れた行は保存済みの削除を表したまま＝受理で Added にしない");
        model
            .Orders.RemovedItems.Should()
            .BeEmpty("削除追跡を経由せずに外す＝次の保存の削除対象にならない");
    }

    /// <summary>em-input-slot-arm の行の Id</summary>
    public static TheoryData<string> InputSlotArmIds => EditModelScenarioRows.InputSlotArms.Ids();

    [Theory(
        DisplayName = "[EM] セッターの値オブジェクトでない腕は変換の枠だけを付け外しし、OnValidate の枠の付け外しは変換エラーを消さない"
    )]
    [MemberData(nameof(InputSlotArmIds))]
    public void InputSlotArm(string id) =>
        QuickER.Tests.GeneratedFixture.EditModelInputSlotArms.Run(
            EditModelScenarioRows.InputSlotArms[id].Input
        );

    /// <summary>em-row-edit の行の Id</summary>
    public static TheoryData<string> RowEditIds => EditModelScenarioRows.RowEdits.Ids();

    [Theory(
        DisplayName = "[EM] IsEditing は行の編集の始まりから確定・取り消し・打ち切りまで true で変わったときだけ通知し、打ち切った後の CancelEdit は何も戻さない"
    )]
    [MemberData(nameof(RowEditIds))]
    public void RowEdit(string id)
    {
        var input = EditModelScenarioRows.RowEdits[id].Input;
        var world = RowEditWorld.Create(input.OnRootRaised, input.NewOrder);

        // 手ごとの食い違いを全部集めて報告する（最初の食い違いで止めると、後の手の値と RowState の巻き戻しが見えない）
        using var scope = new AssertionScope();

        foreach (var step in input.Steps)
        {
            world.ResetCounts();

            if (step.Throws)
            {
                var act = () => step.Act(world);
                act.Should()
                    .Throw<InvalidOperationException>()
                    .WithMessage(CustomerEditModel.RowEditHookFailure);
            }
            else
            {
                step.Act(world);
            }

            if (step.ValueAfter is { } valueAfter)
            {
                world
                    .Value(valueAfter.Target)
                    .Should()
                    .Be(valueAfter.Value, $"{step.Name} の後の {valueAfter.Target} の値");
            }

            foreach (var target in Enum.GetValues<RowEditTarget>())
            {
                var expect = step.Expects.SingleOrDefault(e => e.Target == target);

                // 期待を書いていないモデルは、その手で IsEditing の通知を 1 回も出さない
                world
                    .Notified(target)
                    .Should()
                    .Be(expect?.Notified ?? 0, $"{step.Name} の後の {target} の通知の数");

                if (expect is not null)
                {
                    world
                        .Model(target)
                        .IsEditing.Should()
                        .Be(expect.IsEditing, $"{step.Name} の後の {target} の IsEditing");
                }
            }
        }

        foreach (var final in input.Finals)
        {
            world.Value(final.Target).Should().Be(final.Value, $"{final.Target} の値");
            world
                .Model(final.Target)
                .RowState.Should()
                .Be(final.RowState, $"{final.Target} の RowState");

            if (final.Input is { } inputText)
            {
                world.Input(final.Target).Should().Be(inputText, $"{final.Target} の入力文字列");
            }

            if (final.InputError is { } inputError)
            {
                world
                    .HasInputError(final.Target)
                    .Should()
                    .Be(inputError, $"{final.Target} の欄のエラーの有無");
            }
        }

        if (input.ExpectedStore is { } store)
        {
            world.StoreRows().Should().Equal(store, "最後の店の行");
        }

        if (input.ExpectedRemovedCount is { } removedCount)
        {
            world
                .Root.Orders.RemovedItems.Should()
                .HaveCount(removedCount, "Orders の削除の追跡の数");
        }

        world.Observed.Should().Equal(input.ExpectedObserved ?? []);
    }
}

/// <summary>em-row-edit の行の世界：Mapper で読み込んだ根（注文 1 件と単一の子を持つ）と、同じ行を持つインメモリの店と、IsEditing の通知の数</summary>
internal sealed class RowEditWorld
{
    private readonly Dictionary<RowEditTarget, int> _notified = [];
    private readonly InMemoryDataStore _store = new();
    private CustomerEntity? _built;

    private RowEditWorld(CustomerEditModel root, OrderEditModel order)
    {
        Root = root;
        Order = order;
    }

    /// <summary>手の対象の要素（最初の要素か、新しい行の世界では足した新しい行。コレクションから外した後も同じインスタンス）</summary>
    public OrderEditModel Order { get; }

    /// <summary>行の Mapper</summary>
    public CustomerMapper Mapper { get; } = new();

    /// <summary>根</summary>
    public CustomerEditModel Root { get; }

    /// <summary>根の IsEditing の通知のたびに呼ぶ手が残した記録</summary>
    public List<string> Observed { get; } = [];

    /// <summary>
    /// 世界を作り、根・単一の子・コレクションの要素の IsEditing の通知を数え始める
    /// </summary>
    /// <param name="onRootRaised">根の IsEditing の通知のたびに呼ぶ手（null は何もしない）</param>
    /// <param name="newOrder">手の対象の要素を、Orders の末尾へ足した新しい行（注文 101）にするか</param>
    public static RowEditWorld Create(Action<RowEditWorld>? onRootRaised, bool newOrder = false)
    {
        var mapper = new CustomerMapper();
        var root = mapper.CreateEditModel(BuildEntity(100m));
        var order = root.Orders[0];

        if (newOrder)
        {
            order = NewOrder(101);
            root.Orders.Add(order);
        }

        var world = new RowEditWorld(root, order);
        world.Seed();

        foreach (var target in Enum.GetValues<RowEditTarget>())
        {
            var captured = target;
            world.Model(target).PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(EditModelBaseCore.IsEditing))
                {
                    return;
                }

                world._notified[captured] = world.Notified(captured) + 1;

                if (captured == RowEditTarget.Root)
                {
                    onRootRaised?.Invoke(world);
                }
            };
        }

        return world;
    }

    /// <summary>顧客 1 の新しい注文の EditModel（Added・Memo は memo）</summary>
    /// <param name="orderId">注文の Id</param>
    public static OrderEditModel NewOrder(int orderId)
    {
        var entity = new OrderEntity
        {
            OrderId = orderId,
            CustomerId = 1,
            Amount = 1m,
            Memo = "memo",
        };

        entity.MarkAdded();
        return new OrderMapper().CreateEditModel(entity);
    }

    /// <summary>注文 1 件と単一の子を持つ Unchanged な CustomerEntity を作る</summary>
    /// <param name="balance">根の Balance</param>
    public static CustomerEntity BuildEntity(decimal balance)
    {
        var entity = new CustomerEntity
        {
            CustomerId = 1,
            Name = "customer",
            Balance = balance,
        };

        entity.Orders.Add(
            new OrderEntity
            {
                OrderId = 100,
                CustomerId = 1,
                Amount = 5m,
                Memo = "memo",
            }
        );

        entity.CustomerProfile = new CustomerProfileEntity
        {
            ProfileId = 10,
            CustomerId = 1,
            Bio = "bio",
        };

        MarkGraphUnchanged(entity);
        return entity;
    }

    /// <summary>読み込んだ行（顧客 1・注文 100・プロフィール 10）を店へ書く（保存の手が読む店を根と同じ行にする）</summary>
    private void Seed()
    {
        var customer = BuildEntity(100m);
        EntityBaseCore[] rows = [customer, .. customer.Orders, customer.CustomerProfile!];

        foreach (var row in rows)
        {
            row.MarkAdded();
            _store.Put(row);
        }
    }

    /// <summary>Entity のグラフを全部 Unchanged にする（読み込んだ行・書いた行に見立てる）</summary>
    private static void MarkGraphUnchanged(CustomerEntity entity)
    {
        entity.MarkUnchanged();
        MarkChildrenUnchanged(entity);
    }

    /// <summary>Entity の子を全部 Unchanged にする</summary>
    private static void MarkChildrenUnchanged(CustomerEntity entity)
    {
        foreach (var order in entity.Orders)
        {
            order.MarkUnchanged();
        }

        entity.CustomerProfile?.MarkUnchanged();
    }

    /// <summary>対象のモデル（単一の子は根が今持っているもの・要素は <see cref="Order"/>）</summary>
    public EditModelBaseCore Model(RowEditTarget target) =>
        target switch
        {
            RowEditTarget.Root => Root,
            RowEditTarget.Profile => Root.CustomerProfile!,
            RowEditTarget.Order => Order,
            _ => throw new ArgumentOutOfRangeException(nameof(target), target, null),
        };

    /// <summary>対象の比べる値（根は Balance・単一の子は Bio・要素は Memo）</summary>
    public string? Value(RowEditTarget target) =>
        target switch
        {
            RowEditTarget.Root => EditModelScenarioRows.RenderValue(Root.Balance),
            RowEditTarget.Profile => Root.CustomerProfile!.Bio,
            RowEditTarget.Order => Order.Memo,
            _ => throw new ArgumentOutOfRangeException(nameof(target), target, null),
        };

    /// <summary>対象の欄へ入力する（根は Balance・単一の子は Bio・要素は Memo）</summary>
    public void Edit(RowEditTarget target, string text)
    {
        switch (target)
        {
            case RowEditTarget.Root:
                Root.BindingBalance = text;
                break;
            case RowEditTarget.Profile:
                Root.CustomerProfile!.BindingBio = text;
                break;
            case RowEditTarget.Order:
                Order.BindingMemo = text;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(target), target, null);
        }
    }

    /// <summary>根へ Mapper で読み込み直す（子は作り直され、数えていない新しいインスタンスになる）</summary>
    /// <param name="balance">読み込む Balance</param>
    public void Load(decimal balance) => Mapper.ApplyToEditModel(BuildEntity(balance), Root);

    /// <summary>根から作った Entity のグラフを保存した結果として Mapper の AcceptSaved で受け入れる</summary>
    /// <param name="rootWritten">根を書いた行にするか（false は保存のフックが飛ばした行＝状態を残す。子はどちらも書いた行）</param>
    public void AcceptSaved(bool rootWritten)
    {
        var entity = Mapper.CreateEntity(Root, includeRemoved: true);

        if (rootWritten)
        {
            MarkGraphUnchanged(entity);
        }
        else
        {
            MarkChildrenUnchanged(entity);
        }

        Mapper.AcceptSaved(Root, entity);
    }

    /// <summary>根を保存用に組み立て、組み立てた Entity のグラフを覚える（<see cref="Save"/> と <see cref="AcceptBuilt"/> が使う）</summary>
    public void BuildForSave() => _built = Mapper.CreateEntity(Root, includeRemoved: true);

    /// <summary>覚えた組み立てをインメモリの店へ保存する</summary>
    /// <param name="hooks">保存のフック（null は無し）</param>
    public void Save(ISaveHookRegistry? hooks = null) =>
        new InMemoryCustomerRepository(_store, hooks).SaveAsync(Built).GetAwaiter().GetResult();

    /// <summary>覚えた組み立てを保存した結果として Mapper の AcceptSaved で受け入れる</summary>
    public void AcceptBuilt() => Mapper.AcceptSaved(Root, Built);

    /// <summary>次の保存：根を保存用に組み立て直してフックなしで店へ保存する（受け入れない）</summary>
    public void SaveNext()
    {
        BuildForSave();
        Save();
    }

    /// <summary>店の行（表/キーの順。顧客は Balance も持つ）</summary>
    public IReadOnlyList<string> StoreRows() =>
        [
            .. _store
                .Snapshot<CustomerEntity>()
                .OrderBy(customer => customer.CustomerId)
                .Select(customer =>
                    $"customers/{customer.CustomerId} balance={EditModelScenarioRows.RenderValue(customer.Balance)}"
                ),
            .. _store
                .Snapshot<OrderEntity>()
                .OrderBy(order => order.OrderId)
                .Select(order => $"orders/{order.OrderId}"),
            .. _store
                .Snapshot<CustomerProfileEntity>()
                .OrderBy(profile => profile.ProfileId)
                .Select(profile => $"profiles/{profile.ProfileId}"),
        ];

    /// <summary>対象の比べる欄の入力文字列（根は BindingBalance・単一の子は BindingBio・要素は BindingMemo）</summary>
    public string Input(RowEditTarget target) =>
        target switch
        {
            RowEditTarget.Root => Root.BindingBalance,
            RowEditTarget.Profile => Root.CustomerProfile!.BindingBio,
            RowEditTarget.Order => Order.BindingMemo,
            _ => throw new ArgumentOutOfRangeException(nameof(target), target, null),
        };

    /// <summary>対象の比べる欄にエラーがあるか</summary>
    public bool HasInputError(RowEditTarget target) =>
        Model(target)
            .GetErrors(
                target switch
                {
                    RowEditTarget.Root => nameof(CustomerEditModel.BindingBalance),
                    RowEditTarget.Profile => nameof(CustomerProfileEditModel.BindingBio),
                    RowEditTarget.Order => nameof(OrderEditModel.BindingMemo),
                    _ => throw new ArgumentOutOfRangeException(nameof(target), target, null),
                }
            )
            .Cast<object>()
            .Any();

    /// <summary>覚えた組み立て（組み立てる前に読むと投げる）</summary>
    private CustomerEntity Built =>
        _built ?? throw new InvalidOperationException("保存用の組み立ての手の前に組み立てを読んだ");

    /// <summary>対象がこの手で出した IsEditing の通知の数</summary>
    public int Notified(RowEditTarget target) => _notified.GetValueOrDefault(target);

    /// <summary>通知の数を 0 に戻す（手ごとに数える）</summary>
    public void ResetCounts() => _notified.Clear();
}

/// <summary>
/// <see cref="CustomerEditModel"/> のテスト用の行の編集のフックと確定値の変更のフック（em-row-edit）。投げるか・書くかはインスタンスに持ち（表の行は並列に流れる）、
/// 既定では何もしないので、ほかのテストの振る舞いは変わらない
/// </summary>
public sealed partial class CustomerEditModel
{
    /// <summary>フックが投げる例外の文言</summary>
    internal const string RowEditHookFailure = "row edit hook failure";

    /// <summary>BeginEdit・EndEdit・CancelEdit のフックで投げるか（既定は投げない）</summary>
    internal bool ThrowInRowEditHooks { get; set; }

    partial void OnBeginEdit() => ThrowIfRequested();

    partial void OnEndEdit() => ThrowIfRequested();

    partial void OnCancelEdit() => ThrowIfRequested();

    /// <summary>Name の確定値が変わるたびに Balance の確定値へ書く値（null は書かない。既定は null）</summary>
    internal decimal? BalanceOnNameEdit { get; set; }

    /// <summary>Name の確定値が変わったら、頼まれた値を Balance の確定値へ書く（Balance の入力文字列は書かない）</summary>
    /// <param name="propertyName">変わった確定値のプロパティ名</param>
    protected override void OnConfirmedValueChanged(string propertyName)
    {
        if (propertyName == nameof(Name) && BalanceOnNameEdit is { } balance)
        {
            Balance = balance;
        }
    }

    /// <summary>投げるように頼まれていれば投げる</summary>
    private void ThrowIfRequested()
    {
        if (ThrowInRowEditHooks)
        {
            throw new InvalidOperationException(RowEditHookFailure);
        }
    }
}

/// <summary>
/// <see cref="BlankProbeEditModel"/> のテスト用の OnValidate（em-input-slot-arm）。規則はインスタンスに持ち（表の行は並列に流れる）、
/// 既定の空の規則ではフックは何もしないので、ほかのテストの振る舞いは変わらない
/// </summary>
public sealed partial class BlankProbeEditModel
{
    /// <summary>OnValidate が当てる規則（既定は空）</summary>
    internal IReadOnlyList<QuickER.Tests.GeneratedFixture.ValidationHookRule> ValidationHookRules { get; set; } =
    [];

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
/// <see cref="BlankCodeEditModel"/> のテスト用の OnValidate（em-input-slot-arm）。規則はインスタンスに持ち、既定の空の規則では何もしない
/// </summary>
public sealed partial class BlankCodeEditModel
{
    /// <summary>OnValidate が当てる規則（既定は空）</summary>
    internal IReadOnlyList<QuickER.Tests.GeneratedFixture.ValidationHookRule> ValidationHookRules { get; set; } =
    [];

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

/// <summary>em-blank-null の行の入力</summary>
/// <param name="Set">欄へ文字列を入れる</param>
/// <param name="Confirmed">確定値</param>
/// <param name="BindingName">エラーを引くバインディングのプロパティ名</param>
/// <param name="ExpectedRowState">入力後の RowState。null は照合しない</param>
internal sealed record EditModelBlankNullCase(
    Action<BlankProbeEditModel, string> Set,
    Func<BlankProbeEditModel, object?> Confirmed,
    string BindingName,
    RowState? ExpectedRowState
);

/// <summary>em-blank-required の行の入力</summary>
/// <param name="Setup">EditModel（読み込んだ行か新しい行）</param>
/// <param name="Blank">欄を空欄にする。null は何もしない（新しい行の未入力）</param>
/// <param name="Confirmed">確定値</param>
/// <param name="BindingName">エラーを引くバインディングのプロパティ名</param>
/// <param name="PropertyName">必須エラーの文言に入る確定値のプロパティ名</param>
/// <param name="ReEnter">値を入れ直す。null は入れ直さない</param>
internal sealed record EditModelBlankRequiredCase(
    Func<BlankProbeEditModel> Setup,
    Action<BlankProbeEditModel>? Blank,
    Func<BlankProbeEditModel, object?> Confirmed,
    string BindingName,
    string PropertyName,
    Action<BlankProbeEditModel>? ReEnter
);

/// <summary>em-blank-parse の行の入力</summary>
/// <param name="Set">欄へ文字列を入れる</param>
/// <param name="BadInput">解析できない入力</param>
/// <param name="Confirmed">確定値</param>
/// <param name="ExpectedRetained">変換に失敗した後の確定値（<see cref="EditModelScenarioRows.RenderValue"/> の形）</param>
/// <param name="BindingName">エラーを引くバインディングのプロパティ名</param>
/// <param name="PropertyName">変換エラーの文言に入る確定値のプロパティ名</param>
/// <param name="TypeName">変換エラーの文言に入る型の名前</param>
/// <param name="BlankAfter">続けて空欄を入れ、変換エラーが取り下がって null になることも確かめるか</param>
internal sealed record EditModelBlankParseCase(
    Action<BlankProbeEditModel, string> Set,
    string BadInput,
    Func<BlankProbeEditModel, object?> Confirmed,
    string ExpectedRetained,
    string BindingName,
    string PropertyName,
    string TypeName,
    bool BlankAfter
);

/// <summary>em-removed-graph の行の入力</summary>
/// <param name="Remove">行を削除する（コレクションから外すか、残したまま削除マークするか）</param>
internal sealed record EditModelRemovedGraphCase(Action<CustomerEditModel, OrderEditModel> Remove);

/// <summary>em-removed-accept の行の入力</summary>
/// <param name="Accept">受理する（コレクションの AcceptChanges か、親の AcceptChanges か）</param>
internal sealed record EditModelRemovedAcceptCase(Action<CustomerEditModel> Accept);

/// <summary>em-row-edit の手の対象のモデル</summary>
internal enum RowEditTarget
{
    /// <summary>根の CustomerEditModel</summary>
    Root,

    /// <summary>単一のカスケードの子（CustomerProfile）</summary>
    Profile,

    /// <summary>コレクションのカスケードの子（<see cref="RowEditWorld.Order"/>）</summary>
    Order,
}

/// <summary>em-row-edit の手の後の 1 つのモデルの期待</summary>
/// <param name="Target">モデル</param>
/// <param name="IsEditing">手の後の IsEditing</param>
/// <param name="Notified">その手で上がった IsEditing の通知の数</param>
internal sealed record RowEditExpect(RowEditTarget Target, bool IsEditing, int Notified);

/// <summary>em-row-edit の 1 手</summary>
/// <param name="Name">失敗の文言に出す手の名前</param>
/// <param name="Act">手</param>
/// <param name="Throws">手がフックの例外を投げることを期待するか</param>
/// <param name="Expects">手の後の期待（書かないモデルは通知 0 だけを照合する）</param>
internal sealed record RowEditStep(
    string Name,
    Action<RowEditWorld> Act,
    bool Throws,
    IReadOnlyList<RowEditExpect> Expects
)
{
    /// <summary>手の後の値の期待（null は照合しない）</summary>
    public RowEditValue? ValueAfter { get; init; }
}

/// <summary>em-row-edit の手の後の値の期待</summary>
/// <param name="Target">モデル</param>
/// <param name="Value">値（<see cref="RowEditWorld.Value"/> の形）</param>
internal sealed record RowEditValue(RowEditTarget Target, string Value);

/// <summary>em-row-edit の最後の値と RowState の期待</summary>
/// <param name="Target">モデル</param>
/// <param name="Value">値（<see cref="RowEditWorld.Value"/> の形）</param>
/// <param name="RowState">RowState</param>
internal sealed record RowEditFinal(RowEditTarget Target, string Value, RowState RowState)
{
    /// <summary>入力文字列の期待（<see cref="RowEditWorld.Input"/> の形。null は照合しない）</summary>
    public string? Input { get; init; }

    /// <summary>比べる欄にエラーがあるかの期待（null は照合しない）</summary>
    public bool? InputError { get; init; }
}

/// <summary>em-row-edit の行の入力</summary>
/// <param name="Steps">手の並び</param>
/// <param name="Finals">最後の値と RowState の期待</param>
/// <param name="OnRootRaised">根の IsEditing の通知のたびに呼ぶ手（null は何もしない）</param>
/// <param name="ExpectedObserved"><see cref="RowEditWorld.Observed"/> の期待（null は空）</param>
/// <param name="NewOrder">手の対象の要素を足した新しい行にするか（<see cref="RowEditWorld.Create"/>）</param>
/// <param name="ExpectedRemovedCount">最後の Orders の削除の追跡の数（null は照合しない）</param>
/// <param name="ExpectedStore">最後の店の行（<see cref="RowEditWorld.StoreRows"/> の形。null は照合しない）</param>
internal sealed record EditModelRowEditCase(
    IReadOnlyList<RowEditStep> Steps,
    IReadOnlyList<RowEditFinal> Finals,
    Action<RowEditWorld>? OnRootRaised = null,
    IReadOnlyList<string>? ExpectedObserved = null,
    bool NewOrder = false,
    int? ExpectedRemovedCount = null,
    IReadOnlyList<string>? ExpectedStore = null
);
