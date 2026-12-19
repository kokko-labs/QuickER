using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.Engines;
using Xunit;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// em-repository-check のうち、コレクションの一括の確認（<c>EditModelCollectionRepositoryChecks</c> の
/// <c>ValidateUniquenessAsync</c>・<c>CheckReferencesAsync</c>）の行
/// </summary>
/// <remarks>
/// <para>
/// 一意性は注文（UQ_orders_memo）で確かめる。保存先には注文 10（apple pie）と注文 12（cake）がある。行の照会の後に手を挟む包み
/// （<see cref="RecordingOrderRepository.AfterUniqueAnswer"/>）で、後の行を照会している間に前の行を編集する・行を足す・削除を戻す。
/// 参照は顧客で確かめる。顧客 1 と顧客 5 は参照され、顧客 2 は参照されない。
/// </para>
/// </remarks>
internal static partial class EditModelScenarioRows
{
    /// <summary>コレクションの一括の確認の行の札</summary>
    private static readonly RowTag CollectionCheckTag = RowTag.Reason(
        RowTagKind.NewFeature,
        "EditModel のコレクションの一括の ValidateUniquenessAsync（全行を確かめたときだけ Unique）と CheckReferencesAsync（削除の印の行と抱えた行）を足した区切り editmodel-refs-unique の行"
    );

    private static IEnumerable<ScenarioRow<EditModelRepositoryCheckCase>> CollectionCheckRows() =>
        [
            new(
                "collection-unique-all-unique",
                null,
                "コレクションのどの行も保存先と重ならなければ Unique で、どの行にもエラーを付けない",
                new(async world =>
                {
                    var models = Orders(
                        EditModelRepositoryCheckWorld.NewOrder(21, "banana"),
                        EditModelRepositoryCheckWorld.NewOrder(22, "cherry")
                    );

                    (await models.ValidateUniquenessAsync(world.Orders, Ct))
                        .Should()
                        .Be(UniquenessCheckResult.Unique);
                    models.Should().AllSatisfy(model => model.HasErrors.Should().BeFalse());
                    world.OrderUniqueAsked.Should().Be(2);
                })
            )
            {
                Tag = CollectionCheckTag,
            },
            new(
                "collection-unique-duplicate-on-one-row-registers-there",
                null,
                "保存先と重なる行が 1 つあれば Duplicate で、重複はその行の memo にだけ付く",
                new(async world =>
                {
                    var models = Orders(
                        EditModelRepositoryCheckWorld.NewOrder(21, "banana"),
                        EditModelRepositoryCheckWorld.NewOrder(22, "apple pie")
                    );

                    (await models.ValidateUniquenessAsync(world.Orders, Ct))
                        .Should()
                        .Be(UniquenessCheckResult.Duplicate);
                    MemoErrors(models[0]).Should().BeEmpty();
                    MemoErrors(models[1]).Should().ContainSingle();
                })
            )
            {
                Tag = CollectionCheckTag,
            },
            new(
                "collection-unique-input-and-sibling-slots-kept",
                null,
                "一括の照合は保存先との照合の枠だけを置き換え、入力のエラーとコレクション内の重複の枠を残す",
                new(async world =>
                {
                    var models = Orders(
                        EditModelRepositoryCheckWorld.NewOrder(21, "banana"),
                        EditModelRepositoryCheckWorld.NewOrder(22, "banana"),
                        EditModelRepositoryCheckWorld.NewOrder(23, "apple pie")
                    );
                    models[0].BindingAmount = "not a number";
                    models.Validate().Should().BeFalse("同じ banana の 2 行と変換できない金額");
                    var siblingErrors = MemoErrors(models[1]);
                    siblingErrors.Should().ContainSingle();

                    (await models.ValidateUniquenessAsync(world.Orders, Ct))
                        .Should()
                        .Be(UniquenessCheckResult.Duplicate);
                    models[0]
                        .GetErrors(nameof(OrderEditModel.BindingAmount))
                        .Cast<string>()
                        .Should()
                        .NotBeEmpty("入力のエラーは残る");
                    MemoErrors(models[1])
                        .Should()
                        .Equal(siblingErrors, "コレクション内の重複は残る");
                    MemoErrors(models[2]).Should().ContainSingle("保存先との重複を付ける");
                })
            )
            {
                Tag = CollectionCheckTag,
            },
            new(
                "collection-unique-previous-database-findings-replaced",
                null,
                "前回の一括の照合が付けた重複は、次の照合が置き換える（重なる相手が消えれば Unique でエラーなし）",
                new(async world =>
                {
                    var models = Orders(EditModelRepositoryCheckWorld.NewOrder(21, "apple pie"));

                    (await models.ValidateUniquenessAsync(world.Orders, Ct))
                        .Should()
                        .Be(UniquenessCheckResult.Duplicate);
                    await world.Orders.DeleteAsync(OrderIdValue.Create(10), Ct);

                    (await models.ValidateUniquenessAsync(world.Orders, Ct))
                        .Should()
                        .Be(UniquenessCheckResult.Unique);
                    models[0].HasErrors.Should().BeFalse();
                })
            )
            {
                Tag = CollectionCheckTag,
            },
            new(
                "collection-unique-removed-row-not-queried",
                null,
                "削除の印の行は照会せず、保存先と重なっていても結果に数えない",
                new(async world =>
                {
                    var models = Orders(
                        EditModelRepositoryCheckWorld.NewOrder(21, "banana"),
                        EditModelRepositoryCheckWorld.NewOrder(22, "apple pie")
                    );
                    models[1].MarkRemoved();

                    (await models.ValidateUniquenessAsync(world.Orders, Ct))
                        .Should()
                        .Be(UniquenessCheckResult.Unique);
                    world.OrderUniqueAsked.Should().Be(1);
                    models[1].HasErrors.Should().BeFalse();
                })
            )
            {
                Tag = CollectionCheckTag,
            },
            new(
                "collection-unique-not-confirmed-row",
                null,
                "ある行の照会の間にその行を編集すると、その行は NotConfirmed で、ほかの行が一意でも一括は NotConfirmed",
                new(async world =>
                {
                    var models = Orders(
                        EditModelRepositoryCheckWorld.NewOrder(21, "banana"),
                        EditModelRepositoryCheckWorld.NewOrder(22, "cherry")
                    );
                    world.AfterOrderUniqueAnswer = index =>
                    {
                        if (index == 1)
                        {
                            models[1].BindingMemo = "date";
                        }
                    };

                    (await models.ValidateUniquenessAsync(world.Orders, Ct))
                        .Should()
                        .Be(UniquenessCheckResult.NotConfirmed);
                })
            )
            {
                Tag = CollectionCheckTag,
            },
            new(
                "collection-unique-earlier-row-edited-during-later-query",
                null,
                "後の行を照会している間に確認済みの前の行を編集すると、その行の結論は取り下げられて一括は NotConfirmed",
                new(async world =>
                {
                    var models = Orders(
                        EditModelRepositoryCheckWorld.NewOrder(21, "banana"),
                        EditModelRepositoryCheckWorld.NewOrder(22, "cherry")
                    );
                    world.AfterOrderUniqueAnswer = index =>
                    {
                        if (index == 1)
                        {
                            models[0].BindingMemo = "apple pie";
                        }
                    };

                    (await models.ValidateUniquenessAsync(world.Orders, Ct))
                        .Should()
                        .Be(
                            UniquenessCheckResult.NotConfirmed,
                            "編集後の apple pie は確かめていない（Unique にしない）"
                        );
                })
            )
            {
                Tag = CollectionCheckTag,
            },
            new(
                "collection-unique-row-added-during-run",
                null,
                "照会の間にコレクションへ足した行は確かめていないので、一括は NotConfirmed",
                new(async world =>
                {
                    var models = Orders(
                        EditModelRepositoryCheckWorld.NewOrder(21, "banana"),
                        EditModelRepositoryCheckWorld.NewOrder(22, "cherry")
                    );
                    world.AfterOrderUniqueAnswer = index =>
                    {
                        if (index == 1)
                        {
                            models.Add(EditModelRepositoryCheckWorld.NewOrder(23, "apple pie"));
                        }
                    };

                    (await models.ValidateUniquenessAsync(world.Orders, Ct))
                        .Should()
                        .Be(UniquenessCheckResult.NotConfirmed);
                    world.OrderUniqueAsked.Should().Be(2, "足した行は照会しない");
                })
            )
            {
                Tag = CollectionCheckTag,
            },
            new(
                "collection-unique-row-unremoved-during-run",
                null,
                "照会の間に削除の印を外した行は確かめていないので、一括は NotConfirmed",
                new(async world =>
                {
                    var models = Orders(
                        EditModelRepositoryCheckWorld.NewOrder(21, "banana"),
                        EditModelRepositoryCheckWorld.NewOrder(22, "apple pie")
                    );
                    models[1].MarkRemoved();
                    world.AfterOrderUniqueAnswer = _ => models[1].MarkAdded();

                    (await models.ValidateUniquenessAsync(world.Orders, Ct))
                        .Should()
                        .Be(UniquenessCheckResult.NotConfirmed);
                })
            )
            {
                Tag = CollectionCheckTag,
            },
            new(
                "collection-unique-removed-during-run-not-counted",
                null,
                "照会の後に削除の印を付けた行の重複は、保存しない行なので一括の結果に数えない",
                new(async world =>
                {
                    var models = Orders(
                        EditModelRepositoryCheckWorld.NewOrder(21, "apple pie"),
                        EditModelRepositoryCheckWorld.NewOrder(22, "banana")
                    );
                    world.AfterOrderUniqueAnswer = index =>
                    {
                        if (index == 1)
                        {
                            models[0].MarkRemoved();
                        }
                    };

                    (await models.ValidateUniquenessAsync(world.Orders, Ct))
                        .Should()
                        .Be(UniquenessCheckResult.Unique);
                })
            )
            {
                Tag = CollectionCheckTag,
            },
            new(
                "collection-unique-duplicate-wins-over-not-confirmed",
                null,
                "重複の残る行と確かめられなかった行が両方あれば、一括は Duplicate",
                new(async world =>
                {
                    var models = Orders(
                        EditModelRepositoryCheckWorld.NewOrder(21, "apple pie"),
                        EditModelRepositoryCheckWorld.NewOrder(22, "banana")
                    );
                    world.AfterOrderUniqueAnswer = index =>
                    {
                        if (index == 1)
                        {
                            models[1].BindingMemo = "cherry";
                        }
                    };

                    (await models.ValidateUniquenessAsync(world.Orders, Ct))
                        .Should()
                        .Be(UniquenessCheckResult.Duplicate);
                })
            )
            {
                Tag = CollectionCheckTag,
            },
            new(
                "collection-unique-cancellation-propagates",
                null,
                "取り消しはそのまま投げ、前の行の登録は残る",
                new(async world =>
                {
                    var models = Orders(
                        EditModelRepositoryCheckWorld.NewOrder(21, "apple pie"),
                        EditModelRepositoryCheckWorld.NewOrder(22, "banana"),
                        EditModelRepositoryCheckWorld.NewOrder(23, "cherry")
                    );
                    using var cancellation = new CancellationTokenSource();
                    world.AfterOrderUniqueAnswer = index =>
                    {
                        if (index == 1)
                        {
                            cancellation.Cancel();
                        }
                    };

                    var check = () =>
                        models.ValidateUniquenessAsync(world.Orders, cancellation.Token);

                    await check.Should().ThrowAsync<OperationCanceledException>();
                    world.OrderUniqueAsked.Should().Be(2, "取り消しの後の行は照会しない");
                    MemoErrors(models[0]).Should().ContainSingle("前の行の登録は残る");
                })
            )
            {
                Tag = CollectionCheckTag,
            },
            new(
                "collection-unique-exception-propagates-earlier-findings-kept",
                null,
                "Repository の例外はそのまま投げ、前の行の登録は残り、投げた行の前回の登録は取り下げてある",
                new(async world =>
                {
                    var models = Orders(
                        EditModelRepositoryCheckWorld.NewOrder(21, "apple pie"),
                        EditModelRepositoryCheckWorld.NewOrder(22, "apple pie")
                    );
                    (await models.ValidateUniquenessAsync(world.Orders, Ct))
                        .Should()
                        .Be(UniquenessCheckResult.Duplicate);
                    MemoErrors(models[1]).Should().ContainSingle();
                    world.AfterOrderUniqueAnswer = index =>
                    {
                        if (index == 3)
                        {
                            throw new InvalidOperationException("store unavailable");
                        }
                    };

                    var check = () => models.ValidateUniquenessAsync(world.Orders, Ct);

                    (await check.Should().ThrowAsync<InvalidOperationException>()).WithMessage(
                        "store unavailable"
                    );
                    MemoErrors(models[0]).Should().ContainSingle("前の行の登録は残る");
                    MemoErrors(models[1])
                        .Should()
                        .BeEmpty("投げた行は照会の前に前回の登録を取り下げてある");
                })
            )
            {
                Tag = CollectionCheckTag,
            },
            new(
                "collection-references-removed-rows-only",
                null,
                "コレクションの参照チェックは削除の印の行だけを照会し、参照のあった行だけを返す",
                new(async world =>
                {
                    var models = world.Mapper.CreateEditModels([
                        world.Entity(1),
                        world.Entity(2),
                        world.Entity(5),
                    ]);

                    (await models.CheckReferencesAsync(world.Customers, Ct))
                        .Should()
                        .BeEmpty("削除の印の行が無い");
                    world.AskedCustomerIds.Should().BeEmpty();

                    models[0].MarkRemoved();
                    models[1].MarkRemoved();

                    var found = await models.CheckReferencesAsync(world.Customers, Ct);

                    found.Should().ContainSingle();
                    found[0].Model.Should().BeSameAs(models[0]);
                    found[0].References.Should().ContainSingle();
                    world.AskedCustomerIds.Should().Equal(1, 2);
                })
            )
            {
                Tag = CollectionCheckTag,
            },
            new(
                "collection-references-held-removed-row-counted",
                null,
                "Remove でコレクションが抱えた行も照会し、コレクションに残る削除の印の行の後ろに並べる",
                new(async world =>
                {
                    var models = world.Mapper.CreateEditModels([
                        world.Entity(1),
                        world.Entity(2),
                        world.Entity(5),
                    ]);
                    var held = models[0];
                    models.Remove(held);
                    var listed = models[1];
                    listed.MarkRemoved();

                    var found = await models.CheckReferencesAsync(world.Customers, Ct);

                    found.Select(entry => entry.Model).Should().Equal(listed, held);
                    world.AskedCustomerIds.Should().Equal(5, 1);
                })
            )
            {
                Tag = CollectionCheckTag,
            },
            new(
                "collection-references-discarded-new-row-not-queried",
                null,
                "コレクションの新しい行に削除の印を付けても、保存先の行が無いので照会しない",
                new(async world =>
                {
                    var models = world.Mapper.CreateEditModels([world.Entity(2)]);
                    var added = world.Mapper.CreateEditModel();
                    added.BindingCustomerId = "1";
                    added.BindingName = "Alice";
                    models.Add(added);
                    added.MarkRemoved();

                    (await models.CheckReferencesAsync(world.Customers, Ct)).Should().BeEmpty();
                    world.AskedCustomerIds.Should().BeEmpty();
                })
            )
            {
                Tag = CollectionCheckTag,
            },
            new(
                "collection-references-exception-propagates",
                null,
                "Repository の例外はそのまま投げ、途中までの結果は返さない",
                new(async world =>
                {
                    var models = world.Mapper.CreateEditModels([world.Entity(1), world.Entity(5)]);
                    models[0].MarkRemoved();
                    models[1].MarkRemoved();
                    world.BeforeCustomerAnswer = index =>
                    {
                        if (index == 1)
                        {
                            throw new InvalidOperationException("store unavailable");
                        }
                    };

                    var check = () => models.CheckReferencesAsync(world.Customers, Ct);

                    (await check.Should().ThrowAsync<InvalidOperationException>()).WithMessage(
                        "store unavailable"
                    );
                })
            )
            {
                Tag = CollectionCheckTag,
            },
            new(
                "collection-references-cancellation-propagates",
                null,
                "取り消しはそのまま投げ、取り消しの後の行は照会しない",
                new(async world =>
                {
                    var models = world.Mapper.CreateEditModels([world.Entity(1), world.Entity(5)]);
                    models[0].MarkRemoved();
                    models[1].MarkRemoved();
                    using var cancellation = new CancellationTokenSource();
                    world.BeforeCustomerAnswer = _ => cancellation.Cancel();

                    var check = () =>
                        models.CheckReferencesAsync(world.Customers, cancellation.Token);

                    await check.Should().ThrowAsync<OperationCanceledException>();
                    world.AskedCustomerIds.Should().Equal(1);
                })
            )
            {
                Tag = CollectionCheckTag,
            },
        ];

    /// <summary>テスト全体で使うキャンセルトークン</summary>
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>注文の EditModel のコレクションを作る</summary>
    private static EditModelCollection<OrderEditModel> Orders(params OrderEditModel[] models) =>
        new(models);

    /// <summary>注文の EditModel の memo に付いたエラー</summary>
    private static List<string> MemoErrors(OrderEditModel model) =>
        model.GetErrors(nameof(OrderEditModel.BindingMemo)).Cast<string>().ToList();
}
