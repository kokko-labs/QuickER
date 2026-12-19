using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// EditModel の参照チェック（1 行とコレクション）とコレクションの一括の一意性検証の、実装先ごとの答えの表
/// （<see cref="EditModelValidateUniquenessRuntimeTestsBase{TOrderModel}"/> の派生が流す）
/// </summary>
/// <remarks>
/// <para>
/// 実装先に依らない振る舞い（覚える・忘れる時点・照会しない行・終わりの確認）は QuickER.Tests の EditModel のシナリオ表
/// （em-repository-check）が持つ。この表は、EditModel が保存先の行の値で組んだ Entity を実装先の Repository が数える答え
/// （図の外部キー・ユーザー定義の参照のフック・ユーザー定義の重複チェック）を、QuickER 版 SQLite・インメモリ・リモートで同じ行で確かめる。
/// </para>
/// <para>
/// 保存先には顧客 1（Alice）と、顧客 1 を参照する注文 10（100・apple pie）がある。ユーザー定義の参照のフックは名前が
/// <c>Keeper</c> の顧客に子の表 <see cref="EditModelRepositoryCheckDriver.CustomReferenceTable"/> の参照を返す
/// （リモートはサーバー側のフック）。参照は「子の表(子の列,…)」の文字列で比べる。
/// </para>
/// </remarks>
public static class EditModelRepositoryCheckRows
{
    /// <summary>図の外部キー（注文の顧客）の参照の文字列</summary>
    private const string OrdersReference = "orders(CustomerId)";

    /// <summary>ユーザー定義のフックの参照の文字列</summary>
    private static readonly string KeeperReference =
        EditModelRepositoryCheckDriver.CustomReferenceTable + "()";

    /// <summary>新機能の行の札</summary>
    private static readonly RowTag NewFeatureTag = RowTag.Reason(
        RowTagKind.NewFeature,
        "EditModel の CheckReferencesAsync（保存先の行の値で数える）とコレクションの一括の ValidateUniquenessAsync・CheckReferencesAsync を足した区切り editmodel-refs-unique の、実装先ごとの答えの行"
    );

    /// <summary>行の表</summary>
    public static ScenarioTable<EditModelRepositoryCheckCase> Table { get; } =
        new("EditModelRepositoryCheck", Rows());

    /// <summary>Theory の行 Id</summary>
    public static TheoryData<string> Ids => Table.Ids();

    private static IEnumerable<ScenarioRow<EditModelRepositoryCheckCase>> Rows() =>
        [
            Row(
                "loaded-referenced",
                "読み込んだ顧客を注文が参照していれば、図の外部キーの参照を返す",
                async driver =>
                {
                    var model = await driver.LoadCustomerAsync(1);

                    (await driver.CheckReferencesAsync(model)).Should().Equal(OrdersReference);
                }
            ),
            Row(
                "loaded-unreferenced",
                "読み込んだ顧客を何も参照していなければ空",
                async driver =>
                {
                    await driver.InsertCustomerAsync(2, "Bob");
                    var model = await driver.LoadCustomerAsync(2);

                    (await driver.CheckReferencesAsync(model)).Should().BeEmpty();
                }
            ),
            Row(
                "key-edited-to-unreferenced-counts-stored",
                "参照される顧客の主キーを参照されない値へ編集しても、読み込んだキーで数える",
                async driver =>
                {
                    await driver.InsertCustomerAsync(2, "Bob");
                    var model = await driver.LoadCustomerAsync(1);
                    driver.SetCustomerId(model, 2);

                    (await driver.CheckReferencesAsync(model)).Should().Equal(OrdersReference);
                }
            ),
            Row(
                "key-edited-to-referenced-counts-stored",
                "参照されない顧客の主キーを参照される値へ編集しても、読み込んだキーで数える（空）",
                async driver =>
                {
                    await driver.InsertCustomerAsync(2, "Bob");
                    var model = await driver.LoadCustomerAsync(2);
                    driver.SetCustomerId(model, 1);

                    (await driver.CheckReferencesAsync(model)).Should().BeEmpty();
                }
            ),
            Row(
                "new-row-with-referenced-key-empty",
                "新しい行は、参照されるキーを入力しても照会せずに空",
                async driver =>
                {
                    var model = driver.NewCustomer(1, "Alice");

                    (await driver.CheckReferencesAsync(model)).Should().BeEmpty();
                }
            ),
            Row(
                "removed-row-counted",
                "削除の印を付けた読み込んだ行も数える",
                async driver =>
                {
                    var model = await driver.LoadCustomerAsync(1);
                    driver.MarkRemoved(model);

                    (await driver.CheckReferencesAsync(model)).Should().Equal(OrdersReference);
                }
            ),
            Row(
                "custom-check-on-stored-name",
                "ユーザー定義のフックは、読み込んだ行の主キーでない列（名前）で参照を返す",
                async driver =>
                {
                    await driver.InsertCustomerAsync(3, EditModelRepositoryCheckDriver.KeeperName);
                    var model = await driver.LoadCustomerAsync(3);

                    (await driver.CheckReferencesAsync(model)).Should().Equal(KeeperReference);
                }
            ),
            Row(
                "custom-check-ignores-edited-name",
                "名前を編集しても、ユーザー定義のフックは読み込んだ名前で数える（足しも消しもしない）",
                async driver =>
                {
                    await driver.InsertCustomerAsync(2, "Bob");
                    await driver.InsertCustomerAsync(3, EditModelRepositoryCheckDriver.KeeperName);
                    var bob = await driver.LoadCustomerAsync(2);
                    var keeper = await driver.LoadCustomerAsync(3);
                    driver.SetCustomerName(bob, EditModelRepositoryCheckDriver.KeeperName);
                    driver.SetCustomerName(keeper, "Zed");

                    (await driver.CheckReferencesAsync(bob)).Should().BeEmpty();
                    (await driver.CheckReferencesAsync(keeper)).Should().Equal(KeeperReference);
                }
            ),
            Row(
                "accept-saved-insert-then-child-counted",
                "新しい行を保存して受け入れた後は、保存した行の値で照会し、後から足した子の参照を数える",
                async driver =>
                {
                    var model = driver.NewCustomer(4, "Dana");
                    await driver.SaveCustomerAsync(model);
                    (await driver.CheckReferencesAsync(model)).Should().BeEmpty();

                    await driver.InsertOrderAsync(20, 4, 40m, "tart");

                    (await driver.CheckReferencesAsync(model)).Should().Equal(OrdersReference);
                }
            ),
            Row(
                "collection-references-removed-and-held-rows",
                "コレクションの参照チェックは、残る削除の印の行 → Remove で抱えた行の順に、参照のあった行だけを返す",
                async driver =>
                {
                    await driver.InsertCustomerAsync(2, "Bob");
                    await driver.InsertCustomerAsync(3, EditModelRepositoryCheckDriver.KeeperName);
                    var alice = await driver.LoadCustomerAsync(1);
                    var bob = await driver.LoadCustomerAsync(2);
                    var keeper = await driver.LoadCustomerAsync(3);

                    var found = await driver.CheckCollectionReferencesAsync(
                        [alice, bob, keeper],
                        markRemoved: [bob, keeper],
                        removeFromCollection: [alice]
                    );

                    found
                        .Should()
                        .Equal(
                            new EditModelReferenceAnswer(keeper, [KeeperReference]),
                            new EditModelReferenceAnswer(alice, [OrdersReference])
                        );
                }
            ),
            Row(
                "collection-duplicate-on-store",
                "コレクションの一括の一意性検証は、保存先と重なる単一列と複合の一意制約を、それぞれの行の構成列へ付けて Duplicate",
                async driver =>
                {
                    var memo = driver.NewOrder("99", 2, 12m, "apple pie");
                    var composite = driver.NewOrder("98", 1, 100m, "pear");
                    var unique = driver.NewOrder("97", 2, 30m, "plum");

                    (await driver.ValidateUniquenessCollectionAsync([memo, composite, unique], []))
                        .Should()
                        .Be("Duplicate");
                    driver.OrderErrors(memo).Should().Equal("BindingMemo");
                    driver
                        .OrderErrors(composite)
                        .Should()
                        .Equal("BindingAmount", "BindingCustomerId");
                    driver.OrderErrors(unique).Should().BeEmpty();
                }
            ),
            Row(
                "collection-custom-check",
                "コレクションの一括の一意性検証は、ユーザー定義の重複チェックの違反も構成列へ付けて Duplicate",
                async driver =>
                {
                    var reserved = driver.NewOrder("99", 2, driver.CustomCheckAmount, "pear");
                    var unique = driver.NewOrder("98", 2, 12m, "plum");

                    (await driver.ValidateUniquenessCollectionAsync([unique, reserved], []))
                        .Should()
                        .Be("Duplicate");
                    driver.OrderErrors(reserved).Should().Equal("BindingAmount");
                    driver.OrderErrors(unique).Should().BeEmpty();
                }
            ),
            Row(
                "collection-removed-not-counted",
                "削除の印の行は保存先と重なっていても照会せず、残りが一意なら Unique",
                async driver =>
                {
                    var removed = driver.NewOrder("99", 2, 12m, "apple pie");
                    var unique = driver.NewOrder("98", 2, 13m, "plum");

                    (await driver.ValidateUniquenessCollectionAsync([removed, unique], [removed]))
                        .Should()
                        .Be("Unique");
                    driver.OrderErrors(removed).Should().BeEmpty();
                }
            ),
        ];

    /// <summary>札つきの行を作る</summary>
    private static ScenarioRow<EditModelRepositoryCheckCase> Row(
        string id,
        string description,
        Func<EditModelRepositoryCheckDriver, Task> run
    ) => new(id, null, description, new(run)) { Tag = NewFeatureTag };
}

/// <summary>表の行の入力</summary>
/// <param name="Run">実装先の手を受けて手と表明を流す手順</param>
public sealed record EditModelRepositoryCheckCase(Func<EditModelRepositoryCheckDriver, Task> Run);

/// <summary>コレクションの参照チェックの答えの 1 件（どの EditModel か・参照の文字列）</summary>
/// <param name="Model">参照のあった EditModel（派生が組んだもの）</param>
/// <param name="References">参照の文字列（「子の表(子の列,…)」）</param>
public sealed record EditModelReferenceAnswer(object Model, IReadOnlyList<string> References)
{
    /// <inheritdoc />
    public bool Equals(EditModelReferenceAnswer? other) =>
        other is not null
        && ReferenceEquals(Model, other.Model)
        && References.SequenceEqual(other.References);

    /// <inheritdoc />
    public override int GetHashCode() =>
        System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Model);
}

/// <summary>表の行が実装先の EditModel と保存先を操作する手（EditModel は型が実装先ごとに違うので object で受け渡す）</summary>
public abstract class EditModelRepositoryCheckDriver
{
    /// <summary>ユーザー定義の参照のフックが参照を返す顧客の名前</summary>
    public const string KeeperName = "Keeper";

    /// <summary>ユーザー定義の参照のフックが返す参照の子の表の名前</summary>
    public const string CustomReferenceTable = "ledger";

    /// <summary>ユーザー定義の重複チェックが予約済みとして弾く金額</summary>
    public abstract decimal CustomCheckAmount { get; }

    /// <summary>保存先へ顧客を入れる</summary>
    public abstract Task InsertCustomerAsync(int customerId, string name);

    /// <summary>保存先へ注文を入れる</summary>
    public abstract Task InsertOrderAsync(int orderId, int customerId, decimal amount, string memo);

    /// <summary>保存先の顧客を読み、Mapper で EditModel にする</summary>
    public abstract Task<object> LoadCustomerAsync(int customerId);

    /// <summary>入力済みの新しい顧客の EditModel</summary>
    public abstract object NewCustomer(int customerId, string name);

    /// <summary>顧客の EditModel の主キーの入力を書き換える</summary>
    public abstract void SetCustomerId(object model, int customerId);

    /// <summary>顧客の EditModel の名前の入力を書き換える</summary>
    public abstract void SetCustomerName(object model, string name);

    /// <summary>EditModel に削除の印を付ける</summary>
    public abstract void MarkRemoved(object model);

    /// <summary>顧客の EditModel を Mapper で Entity にして保存し、AcceptSaved で受け入れる</summary>
    public abstract Task SaveCustomerAsync(object model);

    /// <summary>顧客の EditModel の参照チェックの答え（参照の文字列）</summary>
    public abstract Task<IReadOnlyList<string>> CheckReferencesAsync(object model);

    /// <summary>
    /// 顧客の EditModel のコレクションを組み、<paramref name="markRemoved"/> に削除の印を付け、
    /// <paramref name="removeFromCollection"/> を Remove してから、コレクションの参照チェックの答えを返す
    /// </summary>
    public abstract Task<IReadOnlyList<EditModelReferenceAnswer>> CheckCollectionReferencesAsync(
        IReadOnlyList<object> models,
        IReadOnlyList<object> markRemoved,
        IReadOnlyList<object> removeFromCollection
    );

    /// <summary>入力済みの注文の EditModel</summary>
    public abstract object NewOrder(string orderId, int customerId, decimal amount, string memo);

    /// <summary>
    /// 注文の EditModel のコレクションを組み、<paramref name="markRemoved"/> に削除の印を付けてから、
    /// コレクションの一括の一意性検証の結果の名前を返す
    /// </summary>
    public abstract Task<string> ValidateUniquenessCollectionAsync(
        IReadOnlyList<object> models,
        IReadOnlyList<object> markRemoved
    );

    /// <summary>注文の EditModel のエラーが付いたバインディングプロパティの名前（序数の順）</summary>
    public IReadOnlyList<string> OrderErrors(object model)
    {
        var errors = (INotifyDataErrorInfo)model;

        return OrderBindingProperties
            .Where(name => ((IEnumerable)errors.GetErrors(name)).Cast<object>().Any())
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>注文の EditModel のバインディングプロパティの名前（生成物に依らず同じ）</summary>
    private static readonly string[] OrderBindingProperties =
    [
        "BindingOrderId",
        "BindingCustomerId",
        "BindingAmount",
        "BindingMemo",
    ];
}
