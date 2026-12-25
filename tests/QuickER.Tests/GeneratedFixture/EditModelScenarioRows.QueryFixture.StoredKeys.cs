using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// em-saved-rows の、保存済みの行の主キーの打ち直し：保存用の組み立てと <c>Validate</c> が断り、元のキーへ戻せば保存できる
/// </summary>
/// <remarks>
/// 手の組み合わせごとの断りは操作の列のエンジンの表明 13 が見る。ここには、店が変わらないこと・文の中身・<c>Validate</c>・
/// 組み立ての記録と受け入れの間の打ち直しだけを置く。複合キー・バイナリ・日時の時差のキーは <c>CodegenCaseTests</c> の行
/// <c>exec-edit-model-stored-values*</c> が見る。
/// </remarks>
internal static partial class EditModelScenarioRows
{
    private static readonly RowTag StoredKeyTag = RowTag.Ledger("editmodel-stored-key-edited");

    private static IEnumerable<ScenarioRow<EditModelSavedRowsCase>> StoredKeyRows() =>
        [
            Saved(
                "key-edited-to-another-row-refused",
                "保存済みの行の主キーをほかの行のキー・無いキーへ打ち直した保存は、どの状態の行でも書く前に型・列・元のキー・今のキーを名指して断られ、戻せば保存できる",
                StoredKeyTag,
                async _ =>
                {
                    Action<EditModelSavedRowsDesk, OrderEditModel>[] states =
                    [
                        (_, _) => { },
                        (_, order) => order.BindingMemo = "edited",
                        (_, order) => order.MarkUnchanged(),
                        (_, order) => order.MarkRemoved(),
                        (desk, order) => desk.Root.Orders.Remove(order),
                    ];

                    foreach (var state in states)
                    {
                        foreach (var key in new[] { "101", "555" })
                        {
                            var desk = new EditModelSavedRowsDesk();
                            var before = await desk.RowsAsync();
                            var order = desk.Order(100);
                            order.BindingOrderId = key;
                            state(desk, order);

                            await RefusedKeyAsync(
                                desk,
                                nameof(OrderEditModel),
                                "OrderId",
                                "100",
                                key
                            );

                            order.BindingOrderId = "100";
                            await desk.SaveAllAsync();
                            (await desk.RowsAsync())
                                .Should()
                                .Be(order.IsRemoved || order.IsAdded ? "101>1" : before);
                        }
                    }
                }
            ),
            Saved(
                "key-edited-root-and-grandchild-refused",
                "根と孫の主キーの打ち直しも断られる",
                StoredKeyTag,
                async desk =>
                {
                    desk.Root.BindingCustomerId = "2";
                    await RefusedKeyAsync(desk, nameof(CustomerEditModel), "CustomerId", "1", "2");
                    desk.Root.BindingCustomerId = "1";

                    desk.Line(1000).BindingLineId = "1001";
                    await RefusedKeyAsync(
                        desk,
                        nameof(OrderLineEditModel),
                        "LineId",
                        "1000",
                        "1001"
                    );
                }
            ),
            Saved(
                "key-edited-validate",
                "Validate は打ち直した主キーを入力欄のエラーにし、戻すとエラーが消える。空のキーは必須のエラーになる",
                StoredKeyTag,
                desk =>
                {
                    var order = desk.Order(100);
                    order.BindingOrderId = "101";
                    order.Validate().Should().BeFalse();
                    ErrorsOf(order)
                        .Should()
                        .Contain("cannot be changed from '100' on a saved row")
                        .And.NotContain("|");

                    order.BindingOrderId = "100";
                    order.Validate().Should().BeTrue();
                    ErrorsOf(order).Should().BeEmpty();

                    order.BindingOrderId = "";
                    order.Validate().Should().BeFalse();
                    ErrorsOf(order).Should().Contain("required").And.NotContain("saved row");
                    return Task.CompletedTask;
                }
            ),
            Saved(
                "key-edited-new-row-free",
                "新しい行と、MarkAdded で新しい行にした行の主キーは、保存するまで打ち直せる。表示用の組み立ては保存済みの行でも断らない",
                StoredKeyTag,
                async desk =>
                {
                    var added = desk.AddCustomer(3);
                    added.BindingCustomerId = "4";
                    added.Validate().Should().BeTrue();
                    var copy = desk.Customers[1];
                    copy.MarkAdded();
                    copy.BindingCustomerId = "5";
                    copy.Validate().Should().BeTrue();
                    await desk.SaveAllAsync();
                    (await desk.CustomersAsync()).Should().Be("1:s1 2:s2 4:n3 5:s2");

                    desk.Root.BindingCustomerId = "9";
                    desk.Mapper.CreateEntity(desk.Root, includeRemoved: false)
                        .CustomerId.Value.Should()
                        .Be(9);
                }
            ),
            Saved(
                "key-edited-after-insert-refused",
                "挿入を受け入れた行は保存済みの行になり、主キーの打ち直しを断られる",
                StoredKeyTag,
                async desk =>
                {
                    var added = desk.AddCustomer(3);
                    await desk.SaveAllAsync();

                    added.BindingCustomerId = "4";
                    await RefusedKeyAsync(desk, nameof(CustomerEditModel), "CustomerId", "3", "4");
                }
            ),
            Saved(
                "key-edited-between-build-and-accept",
                "組み立ての後に打ち直した主キーは、その保存の受け入れを妨げず、次の組み立てが断る。断られた組み立ては前の組み立ての記録を変えない",
                StoredKeyTag,
                async desk =>
                {
                    desk.Root.BindingName = "edited";
                    var entity = desk.Mapper.CreateEntity(desk.Root, includeRemoved: true);
                    desk.Root.BindingCustomerId = "2";
                    await RefusedKeyAsync(desk, nameof(CustomerEditModel), "CustomerId", "1", "2");

                    await desk.SaveAsync([entity]);
                    desk.Mapper.AcceptSaved(desk.Root, entity);
                    (await desk.CustomersAsync()).Should().Be("1:edited 2:s2");
                    await RefusedKeyAsync(desk, nameof(CustomerEditModel), "CustomerId", "1", "2");
                }
            ),
            Saved(
                "key-edited-accept-changes-takes-new-base",
                "AcceptChanges は今の値を保存先の値とみなすので、その後は打ち直した主キーが元のキーになる",
                StoredKeyTag,
                desk =>
                {
                    desk.Root.BindingCustomerId = "9";
                    desk.Root.AcceptChanges();

                    desk.Root.Validate().Should().BeTrue();
                    desk.Root.BindingCustomerId = "1";
                    desk.Root.Validate().Should().BeFalse();
                    return Task.CompletedTask;
                }
            ),
        ];

    /// <summary>根のコレクションの保存用の組み立てが、打ち直した主キーを名指して断り、店が変わらないことを確かめる</summary>
    private static async Task RefusedKeyAsync(
        EditModelSavedRowsDesk desk,
        string modelName,
        string keyName,
        string storedKey,
        string editedKey
    )
    {
        var before = (await desk.CustomersAsync(), await desk.RowsAsync());
        var save = desk.SaveAllAsync;

        (await save.Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should()
            .StartWith(modelName + " cannot be saved")
            .And.Contain($"{keyName} from {storedKey} to {editedKey}");
        (await desk.CustomersAsync(), await desk.RowsAsync()).Should().Be(before);
    }

    /// <summary>注文の主キーの入力欄のエラー</summary>
    private static string ErrorsOf(OrderEditModel order) =>
        string.Join("|", order.GetErrors(nameof(order.BindingOrderId)).Cast<object>());
}
