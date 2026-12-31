using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using AwesomeAssertions;
using Xunit;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>
/// 生成 EditModel と <see cref="EditModelCollection{T}"/> のライフサイクル・グラフ操作 API を、
/// コミット済みフィクスチャ（<c>GeneratedFixture.g.cs</c>）の実型に対して検証する（DB 不要・CI 常時実行）
/// </summary>
/// <remarks>
/// 検証対象は BeginEdit/EndEdit/CancelEdit（IEditableObject）、RevertInput、AcceptChanges、HasGraphChanges、
/// CollectErrors、兄弟／親ナビゲーション（GetNext/GetPrevious/MoveTo*/RemoveFromParent/IndexInParent/ParentModel）、
/// および <see cref="EditModelCollection{T}"/> の AddRange/InsertRange/RemoveAll/RemoveRange/MoveTo/削除追跡。
/// <para>
/// Remove→（Clear）→Add した要素の保存グラフと RemoveRange の範囲外指定は <see cref="EditModelScenarioTests"/> の em-removed・em-range の表にある。
/// </para>
/// </remarks>
public sealed class EditModelLifecycleTests
{
    // ===== テストデータ生成 =====

    /// <summary>子（Orders×n・CustomerProfile）を持つ Unchanged な CustomerEntity を作る</summary>
    private static CustomerEntity BuildCustomerEntity(
        int id,
        string name,
        bool active,
        int orderCount
    )
    {
        var entity = new CustomerEntity
        {
            CustomerId = CustomerIdValue.Create(id),
            Name = NameValue.Create(name),
            IsActive = IsActiveValue.Create(active),
            Balance = BalanceValue.Create(100m),
        };

        for (var i = 0; i < orderCount; i++)
        {
            entity.Orders.Add(
                new OrderEntity
                {
                    OrderId = OrderIdValue.Create(id * 100 + i),
                    CustomerId = CustomerIdValue.Create(id),
                    Amount = AmountValue.Create(10m + i),
                    Memo = MemoValue.Create($"memo{i}"),
                }
            );
        }

        entity.CustomerProfile = new CustomerProfileEntity
        {
            ProfileId = ProfileIdValue.Create(id),
            CustomerId = CustomerIdValue.Create(id),
            Bio = BioValue.Create("bio"),
        };

        return entity;
    }

    /// <summary>ロード済み（RowState=Unchanged）の CustomerEditModel を作る</summary>
    internal static CustomerEditModel LoadedCustomer(int orderCount = 2) =>
        new CustomerMapper().CreateEditModel(BuildCustomerEntity(1, "Alice", true, orderCount));

    /// <summary>ロード済み（RowState=Unchanged）の OrderEditModel を作る</summary>
    private static OrderEditModel LoadedOrder(int orderId = 1) =>
        new OrderMapper().CreateEditModel(
            new OrderEntity
            {
                OrderId = OrderIdValue.Create(orderId),
                CustomerId = CustomerIdValue.Create(1),
                Amount = AmountValue.Create(5m),
                Memo = MemoValue.Create("m"),
            }
        );

    // ===== BeginEdit / EndEdit / CancelEdit =====

    [Fact(
        DisplayName = "CancelEdit: 編集をキャンセルすると入力値も RowState もスナップショットへ戻る"
    )]
    public void CancelEditで値とRowStateが戻る()
    {
        var m = LoadedCustomer();
        m.RowState.Should().Be(RowState.Unchanged);

        m.BeginEdit();
        m.BindingName = "Bob";
        m.Name!.Value.Should().Be("Bob");
        m.RowState.Should().Be(RowState.Updated);

        m.CancelEdit();

        m.BindingName.Should().Be("Alice");
        m.Name!.Value.Should().Be("Alice");
        m.RowState.Should().Be(RowState.Unchanged);
    }

    [Fact(
        DisplayName = "CancelEdit: 取り消すと DB 照合の重複エラーも取り下げられ、検証が通るようになる"
    )]
    public void CancelEditでDB由来の重複エラーが取り下げられる()
    {
        var m = LoadedOrder();
        var original = m.BindingAmount;

        m.BeginEdit();
        m.BindingAmount = "99";

        // 編集した値で DB を照合し、重複していた（保存直前の ValidateUniquenessAsync と同じ経路）
        m.SetDuplicateError(
            nameof(OrderEditModel.BindingAmount),
            "already used",
            DuplicateErrorSource.Database
        );
        m.HasErrors.Should().BeTrue();

        m.CancelEdit();

        // 照合した値そのものが取り消されたので、その所見は無効になる。確定値セッターがロード中は黙っている以上、
        // 取り下げるのはキャンセル側の責務（さもないと Validate() が永続的に false のままになる）
        m.BindingAmount.Should().Be(original);
        m.HasErrors.Should().BeFalse();
        m.Validate(includeChildren: false).Should().BeTrue();
    }

    [Fact(DisplayName = "CancelEdit: 兄弟間の重複エラーは取り下げない（次の兄弟間検証が判断する）")]
    public void CancelEditは兄弟間の重複エラーを触らない()
    {
        var m = LoadedOrder();

        m.BeginEdit();
        m.BindingAmount = "99";
        m.SetDuplicateError(
            nameof(OrderEditModel.BindingAmount),
            "duplicate among siblings",
            DuplicateErrorSource.Siblings
        );

        m.CancelEdit();

        // 兄弟間の所見はコレクションの現状についてのものなので、取り消しでは判断できない
        GetErrors(m, nameof(OrderEditModel.BindingAmount))
            .Should()
            .ContainSingle()
            .Which.Should()
            .Be("duplicate among siblings");
    }

    [Fact(DisplayName = "EndEdit: コミットすると変更は保持される")]
    public void EndEditで変更が保持される()
    {
        var m = LoadedCustomer();

        m.BeginEdit();
        m.BindingName = "Bob";
        m.EndEdit();

        m.BindingName.Should().Be("Bob");
        m.Name!.Value.Should().Be("Bob");
        m.RowState.Should().Be(RowState.Updated);
    }

    [Fact(
        DisplayName = "BeginEdit していない状態の CancelEdit/EndEdit は no-op（例外なし・値不変）"
    )]
    public void 未編集のキャンセルは何もしない()
    {
        var m = LoadedCustomer();

        m.CancelEdit();
        m.EndEdit();

        m.BindingName.Should().Be("Alice");
        m.RowState.Should().Be(RowState.Unchanged);
    }

    // ===== RevertInput =====

    [Fact(DisplayName = "RevertInput: 確定値を各バインディングへ書き戻し、変換エラーを消す")]
    public void RevertInputでエラーが消え値が戻る()
    {
        var m = LoadedCustomer();

        // 数値列に変換不能な入力 → エラーが立つが確定値 CustomerId=1 は据え置き
        m.BindingCustomerId = "abc";
        m.HasErrors.Should().BeTrue();
        m.CustomerId!.Value.Should().Be(1);

        m.RevertInput();

        m.BindingCustomerId.Should().Be("1");
        m.HasErrors.Should().BeFalse();
        m.CustomerId!.Value.Should().Be(1);
    }

    // ===== AcceptChanges =====

    [Fact(DisplayName = "AcceptChanges(false): 自身だけ Unchanged に戻し、子は据え置く")]
    public void AcceptChanges_自身のみ()
    {
        var m = LoadedCustomer();
        m.BindingName = "Bob";
        m.Orders[0].BindingMemo = "changed";
        m.RowState.Should().Be(RowState.Updated);
        m.Orders[0].RowState.Should().Be(RowState.Updated);

        m.AcceptChanges(includeChildren: false);

        m.RowState.Should().Be(RowState.Unchanged);
        // 子はそのまま
        m.Orders[0].RowState.Should().Be(RowState.Updated);
    }

    [Fact(DisplayName = "AcceptChanges(true): グラフ全体を Unchanged にし、削除追跡もクリアする")]
    public void AcceptChanges_グラフ全体()
    {
        var m = LoadedCustomer();
        m.Orders[0].BindingMemo = "changed";
        m.Orders.RemoveAt(1); // 既存要素の削除 → 削除追跡
        m.Orders.RemovedItems.Should().HaveCount(1);
        m.HasGraphChanges().Should().BeTrue();

        // 削除の予定は、保存用に組み立てた後でなければ受け入れられない
        new CustomerMapper().CreateEntity(m, includeRemoved: true);
        m.AcceptChanges(includeChildren: true);

        m.RowState.Should().Be(RowState.Unchanged);
        m.Orders[0].RowState.Should().Be(RowState.Unchanged);
        m.Orders.RemovedItems.Should().BeEmpty();
        m.HasGraphChanges().Should().BeFalse();
    }

    // ===== HasGraphChanges =====

    [Fact(DisplayName = "HasGraphChanges: 子だけ変更があると true=検出、false=自身のみで未検出")]
    public void HasGraphChanges_子の変更()
    {
        var m = LoadedCustomer();
        m.HasGraphChanges().Should().BeFalse();

        m.Orders[0].BindingMemo = "x";

        m.HasGraphChanges(includeChildren: true).Should().BeTrue();
        m.HasGraphChanges(includeChildren: false).Should().BeFalse();
    }

    // ===== CollectErrors =====

    [Fact(DisplayName = "CollectErrors: 根と子（Orders[0]）の必須エラーがパス付きで収集される")]
    public void CollectErrors_パス付き収集()
    {
        var m = new CustomerEditModel();
        m.Orders.Add(new OrderEditModel());

        m.Validate(includeChildren: true).Should().BeFalse();

        var errors = m.CollectErrors(includeChildren: true).ToList();

        // 根の必須エラー（パス空）
        errors.Should().Contain(e => e.Path == string.Empty && e.Property == "BindingName");
        errors.Should().Contain(e => e.Path == string.Empty && e.Property == "BindingCustomerId");
        // 子 Order の必須エラー（パス Orders[0]）
        errors.Should().Contain(e => e.Path == "Orders[0]" && e.Property == "BindingOrderId");
        errors.Should().Contain(e => e.Path == "Orders[0]" && e.Property == "BindingAmount");
    }

    [Fact(DisplayName = "CollectErrors(false): 子を辿らず自身のエラーのみ")]
    public void CollectErrors_自身のみ()
    {
        var m = new CustomerEditModel();
        m.Orders.Add(new OrderEditModel());

        m.Validate(includeChildren: true).Should().BeFalse();

        var ownErrors = m.CollectErrors(includeChildren: false).ToList();

        ownErrors.Should().OnlyContain(e => e.Path == string.Empty);
    }

    // ===== 必須検証が触るエラーの範囲 =====

    /// <summary>指定プロパティのエラー一覧を取り出す</summary>
    private static string[] GetErrors(EditModelBaseCore model, string propertyName) =>
        ((IEnumerable)model.GetErrors(propertyName)).Cast<string>().ToArray();

    [Fact(
        DisplayName = "GetErrors: 返した列挙は取得時点のスナップショット（後続のクリアで壊れない）"
    )]
    public void GetErrorsはスナップショットを返す()
    {
        var m = LoadedOrder();
        m.SetDuplicateError(
            nameof(OrderEditModel.BindingAmount),
            "dup amount",
            DuplicateErrorSource.Database
        );
        m.SetDuplicateError(
            nameof(OrderEditModel.BindingMemo),
            "dup memo",
            DuplicateErrorSource.Database
        );

        var all = m.GetErrors(null);
        var single = m.GetErrors(nameof(OrderEditModel.BindingAmount));

        // バインディング層は受け取った列挙を後から回すため、その間にストアが書き換わり得る。遅延クエリを
        // 返していると、全プロパティ形は「列挙中に変更された辞書」を回すことになる
        m.ClearDuplicateErrors();

        ((IEnumerable)all).Cast<string>().Should().BeEquivalentTo(["dup amount", "dup memo"]);
        ((IEnumerable)single).Cast<string>().Should().Equal("dup amount");
        m.HasErrors.Should().BeFalse();
    }

    [Fact(
        DisplayName = "重複エラー: 未定義の DuplicateErrorSource は既定スロットへ落ちず例外になる"
    )]
    public void 未定義の重複エラーソースは弾かれる()
    {
        var m = LoadedOrder();
        var undefined = (DuplicateErrorSource)99;

        // 登録: どちらのチェックでもない値が黙って Database スロットへ書かれない
        var register = () =>
            m.SetDuplicateError(nameof(OrderEditModel.BindingAmount), "dup", undefined);
        register.Should().Throw<ArgumentOutOfRangeException>();

        // 取り下げ: 所見が実在する状態でも同じ（クリアはスロットを引いてから判断する）
        m.SetDuplicateError(
            nameof(OrderEditModel.BindingAmount),
            "dup",
            DuplicateErrorSource.Siblings
        );
        var clear = () => m.ClearDuplicateErrors(undefined);
        clear.Should().Throw<ArgumentOutOfRangeException>();

        // 対照: 定義済みの値は自分のスロットだけを扱う
        m.ClearDuplicateErrors(DuplicateErrorSource.Database);
        m.HasErrors.Should().BeTrue("消したのは Database 枠だけで、兄弟間の所見は残る");
        m.ClearDuplicateErrors(DuplicateErrorSource.Siblings);
        m.HasErrors.Should().BeFalse();
    }

    [Fact(DisplayName = "必須検証: 変換エラーの付いた欄を必須エラーで上書きしない")]
    public void 必須検証は変換エラーを上書きしない()
    {
        // 変換に失敗するので確定値 Amount は未設定（null）のまま＝必須チェックにも引っかかる状態
        var m = new OrderEditModel { BindingAmount = "abc" };
        m.Amount.Should().BeNull();

        m.Validate(includeChildren: false).Should().BeFalse();

        // 表示されるのは原因が上流の変換エラーのまま（「必須です」で塗り潰さない）
        GetErrors(m, nameof(OrderEditModel.BindingAmount))
            .Should()
            .ContainSingle()
            .Which.Should()
            .Contain("cannot be converted");
    }

    [Fact(DisplayName = "必須検証: 値が入れば自分が付けた必須エラーを消す（確定値の直接代入でも）")]
    public void 必須検証は成立時に自分のエラーを消す()
    {
        var m = new OrderEditModel();

        m.Validate(includeChildren: false).Should().BeFalse();
        GetErrors(m, nameof(OrderEditModel.BindingAmount)).Should().ContainSingle();

        // 確定値の直接代入（Mapper のロードと同じ経路）はバインディングのセッターを通らないため、
        // 必須エラーを消せるのは必須チェック自身だけ
        m.OrderId = OrderIdValue.Create(1);
        m.CustomerId = CustomerIdValue.Create(1);
        m.Amount = AmountValue.Create(10m);

        m.Validate(includeChildren: false).Should().BeTrue();
        m.HasErrors.Should().BeFalse();
    }

    [Fact(DisplayName = "必須検証: 同じ必須エラーの再登録では ErrorsChanged を上げない")]
    public void 必須検証は同値の再登録を通知しない()
    {
        var m = new OrderEditModel();
        var raised = 0;
        m.ErrorsChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OrderEditModel.BindingAmount))
            {
                raised++;
            }
        };

        m.Validate(includeChildren: false).Should().BeFalse();
        raised.Should().Be(1, "最初の登録だけが変化");

        // 未入力のまま何度検証しても、欄の状態は変わっていない＝通知も増えない
        m.Validate(includeChildren: false);
        m.Validate(includeChildren: false);
        raised.Should().Be(1);

        // 文言が変われば欄の見え方が変わるので、そのときは通知する
        var previous = EditModelMessages.Required;

        try
        {
            EditModelMessages.Required = static (_, displayName) => $"{displayName} is missing.";
            m.Validate(includeChildren: false);
            raised.Should().Be(2);
        }
        finally
        {
            EditModelMessages.Required = previous;
        }
    }

    [Fact(
        DisplayName = "ロード中フラグ: 入れ子の ExecuteLoad を抜けても外側のロードは継続中と扱う"
    )]
    public void ロード中フラグは入れ子で解けない()
    {
        var m = LoadedOrder();

        m.ExecuteLoad(() =>
        {
            // 内側のロード（フック等からの再入を模す）が終わっても、外側はまだロード中
            m.ExecuteLoad(() => { });
            m.Amount = AmountValue.Create(99m);
        });

        // ロード中の確定値変更は Updated へ昇格しない（フラグが早く解けると昇格してしまう）
        m.RowState.Should().Be(RowState.Unchanged);
    }

    // ===== 再ロードでの子コレクション差し替え（ChildLink の遅延解決） =====

    [Fact(
        DisplayName = "再ロード: Orders が別インスタンスへ差し替わっても親 Validate/CollectErrors は新しいコレクションを見る"
    )]
    public void 再ロード後のValidateは新しい子コレクションを見る()
    {
        var mapper = new CustomerMapper();
        var m = mapper.CreateEditModel(BuildCustomerEntity(1, "Alice", true, 1));

        // ここで ChildLinks が確定する（旧実装はこの時点の Orders インスタンスを捕捉していた）
        m.Validate().Should().BeTrue();

        // ApplyToEditModel は Orders を丸ごと新しい EditModelCollection へ差し替える
        mapper.ApplyToEditModel(BuildCustomerEntity(2, "Bob", true, 1), m);

        // 差し替え後の子に必須エラーを作る（Amount は必須・空入力で確定値が null になる）
        m.Orders[0].BindingAmount = string.Empty;

        m.Validate().Should().BeFalse();
        m.CollectErrors()
            .Should()
            .Contain(e => e.Path == "Orders[0]" && e.Property == "BindingAmount");
    }

    [Fact(
        DisplayName = "再ロード: HasGraphChanges / AcceptChanges も差し替え後のコレクションを対象にする"
    )]
    public void 再ロード後の変更追跡は新しい子コレクションを対象にする()
    {
        var mapper = new CustomerMapper();
        var m = mapper.CreateEditModel(BuildCustomerEntity(1, "Alice", true, 2));

        // ここで ChildLinks が確定する
        m.HasGraphChanges().Should().BeFalse();

        mapper.ApplyToEditModel(BuildCustomerEntity(2, "Bob", true, 2), m);

        // 差し替え後のコレクションで「要素の変更」と「削除追跡」の両方を起こす
        m.Orders[0].BindingMemo = "changed";
        m.Orders.RemoveAt(1);

        m.HasGraphChanges().Should().BeTrue();

        // 削除の予定は、保存用に組み立てた後でなければ受け入れられない
        mapper.CreateEntity(m, includeRemoved: true);
        m.AcceptChanges();

        m.Orders[0].RowState.Should().Be(RowState.Unchanged);
        m.Orders.RemovedItems.Should().BeEmpty();
        m.HasGraphChanges().Should().BeFalse();
    }

    // ===== GetNext / GetPrevious =====

    [Fact(DisplayName = "GetNext/GetPrevious: 兄弟を辿り、端・非所有では null")]
    public void GetNextとGetPrevious()
    {
        var a = new CustomerEditModel();
        var b = new CustomerEditModel();
        var c = new CustomerEditModel();
        var col = new EditModelCollection<CustomerEditModel> { a, b, c };
        col.Should().HaveCount(3);

        a.GetNext().Should().BeSameAs(b);
        b.GetPrevious().Should().BeSameAs(a);
        c.GetNext().Should().BeNull();
        a.GetPrevious().Should().BeNull();

        new CustomerEditModel().GetNext().Should().BeNull();
    }

    // ===== 位置プロパティ・移動 =====

    [Fact(DisplayName = "IndexInParent/IsFirstInParent/IsLastInParent が現在位置を反映する")]
    public void 位置プロパティ()
    {
        var a = new CustomerEditModel();
        var b = new CustomerEditModel();
        var c = new CustomerEditModel();
        var col = new EditModelCollection<CustomerEditModel> { a, b, c };
        col.Should().HaveCount(3);

        a.IndexInParent.Should().Be(0);
        a.IsFirstInParent.Should().BeTrue();
        a.IsLastInParent.Should().BeFalse();
        b.IndexInParent.Should().Be(1);
        b.IsFirstInParent.Should().BeFalse();
        c.IsLastInParent.Should().BeTrue();

        // 非所有は -1・false
        var orphan = new CustomerEditModel();
        orphan.IndexInParent.Should().Be(-1);
        orphan.IsFirstInParent.Should().BeFalse();
        orphan.IsLastInParent.Should().BeFalse();
    }

    [Fact(DisplayName = "MoveToFirst/Last/Next/Previous が所有コレクション内で順序を並べ替える")]
    public void 移動メソッド()
    {
        var a = new CustomerEditModel();
        var b = new CustomerEditModel();
        var c = new CustomerEditModel();
        var col = new EditModelCollection<CustomerEditModel> { a, b, c };
        col.IndexOf(b).Should().Be(1);

        c.MoveToFirst().Should().BeTrue();
        col.IndexOf(c).Should().Be(0); // [c,a,b]

        c.MoveToLast().Should().BeTrue();
        col.IndexOf(c).Should().Be(2); // [a,b,c]

        a.MoveToNext().Should().BeTrue();
        col.IndexOf(a).Should().Be(1); // [b,a,c]

        c.MoveToPrevious().Should().BeTrue();
        col.IndexOf(c).Should().Be(1); // [b,c,a]

        // 既に端にいる場合は false
        col[0].MoveToPrevious().Should().BeFalse();
        col[^1].MoveToNext().Should().BeFalse();
    }

    // ===== RemoveFromParent =====

    [Fact(DisplayName = "RemoveFromParent: 所有コレクションから外し、非所有では false")]
    public void RemoveFromParent()
    {
        var a = new CustomerEditModel();
        var b = new CustomerEditModel();
        var col = new EditModelCollection<CustomerEditModel> { a, b };

        b.RemoveFromParent().Should().BeTrue();
        col.Should().Contain(a).And.NotContain(b);
        // 既に外れているので false
        b.RemoveFromParent().Should().BeFalse();
        new CustomerEditModel().RemoveFromParent().Should().BeFalse();
    }

    // ===== ParentModel（型付き） =====

    [Fact(
        DisplayName = "ParentModel: 子（Orders 要素・CustomerProfile）がカスケード親 Customer を型付きで指す"
    )]
    public void ParentModel_型付き親参照()
    {
        var m = LoadedCustomer();

        CustomerEditModel? orderParent = m.Orders[0].ParentModel;
        orderParent.Should().BeSameAs(m);

        CustomerEditModel? profileParent = m.CustomerProfile!.ParentModel;
        profileParent.Should().BeSameAs(m);
    }

    // ===== EditModelCollection: AddRange / InsertRange =====

    [Fact(DisplayName = "AddRange/InsertRange: 複数要素の末尾追加・指定位置挿入")]
    public void AddRangeとInsertRange()
    {
        var col = new EditModelCollection<OrderEditModel>();
        var o1 = new OrderEditModel();
        var o2 = new OrderEditModel();
        var o3 = new OrderEditModel();
        col.AddRange(new[] { o1, o2, o3 });
        col.Should().HaveCount(3);

        var i1 = new OrderEditModel();
        var i2 = new OrderEditModel();
        col.InsertRange(1, new[] { i1, i2 });

        col.Should().HaveCount(5);
        col[0].Should().BeSameAs(o1);
        col[1].Should().BeSameAs(i1);
        col[2].Should().BeSameAs(i2);
        col[3].Should().BeSameAs(o2);
        col[4].Should().BeSameAs(o3);
        // 挿入要素も所有者が設定される
        i1.IndexInParent.Should().Be(1);
    }

    // ===== EditModelCollection: 範囲操作の位置通知は末尾 1 回 =====

    [Fact(
        DisplayName = "AddRange/InsertRange: 位置通知は要素ごとでなく操作末尾の 1 回だけ撃たれる"
    )]
    public void 範囲追加の位置通知は一括()
    {
        var col = new EditModelCollection<OrderEditModel>();
        var first = new OrderEditModel();
        col.Add(first);

        // 既存要素 1 件へ、AddRange(n) 中に届く IndexInParent 通知を数える
        var indexNotifications = 0;
        first.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OrderEditModel.IndexInParent))
            {
                indexNotifications++;
            }
        };

        var collectionEvents = 0;
        col.CollectionChanged += (_, _) => collectionEvents++;

        col.AddRange(Enumerable.Range(0, 10).Select(_ => new OrderEditModel()).ToArray());

        // CollectionChanged は従来どおり 1 要素 1 回（意味論不変）・位置通知の全体ブロードキャストは末尾 1 回
        collectionEvents.Should().Be(10);
        indexNotifications
            .Should()
            .Be(1, "挿入ごとの全要素ブロードキャストは要素数の二乗で膨らむため末尾 1 回へ畳む");

        indexNotifications = 0;
        col.InsertRange(0, [new OrderEditModel(), new OrderEditModel()]);
        indexNotifications.Should().Be(1);

        // 通知が畳まれても最終状態の位置は正しい（値は読み取り時に実算される）
        first.IndexInParent.Should().Be(2);
        col[^1].IsLastInParent.Should().BeTrue();
    }

    [Fact(
        DisplayName = "RemoveAll/RemoveRange: 残存要素への位置通知は末尾 1 回・外された要素自身への個別通知は維持"
    )]
    public void 範囲削除の位置通知は一括()
    {
        var col = new EditModelCollection<OrderEditModel>();
        col.AddRange(Enumerable.Range(0, 5).Select(_ => new OrderEditModel()).ToArray());
        var survivor = col[4];
        var removedFirst = col[0];

        var survivorNotifications = 0;
        survivor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OrderEditModel.IndexInParent))
            {
                survivorNotifications++;
            }
        };

        var removedNotified = false;
        removedFirst.PropertyChanged += (_, e) =>
            removedNotified |= e.PropertyName == nameof(OrderEditModel.IndexInParent);

        col.RemoveRange(0, 2);

        survivorNotifications
            .Should()
            .Be(1, "残存要素への全体ブロードキャストは操作末尾の 1 回だけ");
        removedNotified
            .Should()
            .BeTrue("外された要素自身は従来どおり個別に位置通知（-1）を受け取る");
        survivor.IndexInParent.Should().Be(2);

        // RemoveAll も同じ畳み方で、削除追跡（RemovedItems）の意味論は不変
        var tracked = col.Count;
        col.RemoveAll();
        col.Should().BeEmpty();
        col.RemovedItems.Should().HaveCount(tracked + 2);

        // 空コレクションへの空 AddRange はブロードキャスト自体を撃たない
        var silent = new EditModelCollection<OrderEditModel>();
        var probe = new OrderEditModel();
        silent.Add(probe);
        var probeNotifications = 0;
        probe.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OrderEditModel.IndexInParent))
            {
                probeNotifications++;
            }
        };
        silent.AddRange([]);
        probeNotifications.Should().Be(0);
    }

    [Fact(DisplayName = "範囲操作の例外中断は末尾ブロードキャストを撃たず、抑止深度は復帰する")]
    public void 範囲操作の例外契約()
    {
        var col = new EditModelCollection<OrderEditModel>();
        var first = new OrderEditModel();
        col.Add(first);

        var notifications = 0;
        first.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OrderEditModel.IndexInParent))
            {
                notifications++;
            }
        };

        static IEnumerable<OrderEditModel> Faulting()
        {
            yield return new OrderEditModel();
            yield return new OrderEditModel();
            throw new InvalidOperationException("boom");
        }

        // 範囲は挿入の前に読み切って確かめるので、列挙の途中の例外は何も挿入しない
        Assert.Throws<InvalidOperationException>(() => col.AddRange(Faulting()));
        col.Should().HaveCount(1);

        // CollectionChanged のハンドラが 2 つ目の挿入で投げると、途中で止まる
        void Refusing(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (col.Count == 3)
            {
                throw new InvalidOperationException("boom");
            }
        }

        col.CollectionChanged += Refusing;
        Assert.Throws<InvalidOperationException>(() =>
            col.AddRange([new OrderEditModel(), new OrderEditModel(), new OrderEditModel()])
        );
        col.CollectionChanged -= Refusing;

        // 成立済みの挿入は残るが、末尾ブロードキャストは撃たない（unwind 経路で購読者コードを
        // 走らせると元例外がハンドラ例外で置換され得るため＝XmlDoc に明記した契約）
        col.Should().HaveCount(3);
        notifications.Should().Be(0);
        first
            .IsFirstInParent.Should()
            .BeTrue("位置プロパティは読み取り時に実算されるため通知に依らず正しい");

        // 抑止深度は finally で復帰済み＝次の単発 Add は従来どおりブロードキャストされる
        col.Add(new OrderEditModel());
        notifications.Should().Be(1);
    }

    [Fact(
        DisplayName = "CollectionChanged ハンドラからの入れ子範囲操作は最外の末尾 1 回に合流する"
    )]
    public void 入れ子範囲操作の通知合流()
    {
        var col = new EditModelCollection<OrderEditModel>();
        var first = new OrderEditModel();
        col.Add(first);

        var notifications = 0;
        first.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OrderEditModel.IndexInParent))
            {
                notifications++;
            }
        };

        var nested = false;
        col.CollectionChanged += (_, _) =>
        {
            if (!nested)
            {
                nested = true;
                col.AddRange([new OrderEditModel(), new OrderEditModel()]);
            }
        };

        col.AddRange([new OrderEditModel()]);

        // 抑止はカウンタなので、内側の範囲操作が外側の抑止を解除しない（bool だと内側の finally で
        // 解除され、以降の挿入が要素ごとのブロードキャストへ退化する）
        col.Should().HaveCount(4);
        notifications.Should().Be(1, "入れ子の範囲操作の位置通知は最外の操作末尾 1 回に合流する");
    }

    /// <summary>
    /// 操作の列のエンジンが作れない入口（コンストラクタ・範囲の途中のハンドラ）が、同じインスタンスを 2 回入れる形を断ることを検証する
    /// </summary>
    /// <remarks>
    /// <para>
    /// 行 <c>constructor-duplicate</c> は、初期の並びに同じインスタンスを 2 回渡すコンストラクタが断り、どの要素も持ち主を持たないまま残ることを表明する。
    /// コンストラクタの検査を外すとこの行が赤になる。
    /// </para>
    /// <para>
    /// 行 <c>handler-inserts-later-element</c> は、範囲の最初の要素の CollectionChanged のハンドラが、範囲の後ろの要素と同じインスタンスを先に入れたとき、
    /// 範囲がその要素を入れずに断り、並びがハンドラの入れた後のまま残ることを表明する。
    /// ハンドラが要素を入れた後も範囲の検査で済ませる（1 つずつの検査に戻さない）とこの行が赤になる。
    /// </para>
    /// <para>
    /// どちらの形も、操作の列のエンジンの作らない形の宣言（<c>collection-constructor</c>・<c>handler-inserts-during-range</c>）がこの表を守りに名指しする。
    /// </para>
    /// </remarks>
    /// <param name="form">入口の形</param>
    [Theory(DisplayName = "範囲の操作の入口は、同じインスタンスを 2 回入れる形を入れ過ぎずに断る")]
    [InlineData("constructor-duplicate")]
    [InlineData("handler-inserts-later-element")]
    public void RangeEntrances_RefuseSameInstanceTwice(string form)
    {
        switch (form)
        {
            case "constructor-duplicate":
            {
                var twice = new OrderEditModel();
                var other = new OrderEditModel();

                Assert.Throws<InvalidOperationException>(() =>
                    new EditModelCollection<OrderEditModel>([twice, other, twice])
                );

                twice
                    .IndexInParent.Should()
                    .Be(-1, "断ったコンストラクタはどの要素の持ち主にもならない");
                other
                    .IndexInParent.Should()
                    .Be(-1, "断ったコンストラクタはどの要素の持ち主にもならない");
                break;
            }
            case "handler-inserts-later-element":
            {
                var col = new EditModelCollection<OrderEditModel>();
                var first = new OrderEditModel();
                col.Add(first);

                var head = new OrderEditModel();
                var later = new OrderEditModel();
                var inserted = false;
                col.CollectionChanged += (_, _) =>
                {
                    if (!inserted)
                    {
                        inserted = true;
                        col.Add(later);
                    }
                };

                Assert.Throws<InvalidOperationException>(() => col.AddRange([head, later]));

                col.Should()
                    .Equal(
                        [first, head, later],
                        "範囲は後ろの要素を入れずに断り、並びはハンドラの入れた後のまま残る"
                    );
                later.IndexInParent.Should().Be(2);
                break;
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(form), form, null);
        }
    }

    // ===== EditModelCollection: 削除追跡・AcceptRemoved =====

    [Fact(
        DisplayName = "RemovedItems/AcceptRemoved: 既存要素は削除追跡され Added 要素は追跡されない"
    )]
    public void 削除追跡()
    {
        var existing = new OrderEditModel(); // 既定 Unchanged → 追跡対象
        var added = new OrderEditModel();
        added.MarkAdded(); // Added → 追跡対象外
        var col = new EditModelCollection<OrderEditModel> { existing, added };

        col.Remove(existing);
        col.RemovedItems.Should().ContainSingle().Which.Should().BeSameAs(existing);
        existing.RowState.Should().Be(RowState.Removed);
        col.HasChanges.Should().BeTrue();

        col.Remove(added);
        col.RemovedItems.Should().ContainSingle(); // added は追跡されない

        col.AcceptRemoved();
        col.RemovedItems.Should().BeEmpty();
        col.HasChanges.Should().BeFalse();
    }

    // ===== EditModelCollection: RemoveAll / RemoveRange =====

    [Fact(DisplayName = "RemoveAll: 全既存要素を削除追跡付きで、コレクション順のまま外す")]
    public void RemoveAll()
    {
        var a = new OrderEditModel();
        var b = new OrderEditModel();
        var c = new OrderEditModel();
        var col = new EditModelCollection<OrderEditModel> { a, b, c };

        col.RemoveAll();

        col.Should().BeEmpty();
        col.RemovedItems.Should().HaveCount(3);
        // 先頭から外すため、削除追跡はコレクションの並び順を保つ（末尾からだと逆順になる）
        col.RemovedItems.Should().Equal(a, b, c);
    }

    // ===== EditModelCollection: 削除の取り消し（Remove → Add） =====

    [Fact(
        DisplayName = "Remove→Add: 同じ要素を戻すと削除追跡が解除され RowState も削除前へ復元される"
    )]
    public void 削除の取り消し()
    {
        var order = LoadedOrder();
        order.BindingMemo = "edited"; // Unchanged → Updated（削除前の状態）
        var col = new EditModelCollection<OrderEditModel> { order };

        col.Remove(order);
        order.RowState.Should().Be(RowState.Removed);

        col.Add(order);

        col.RemovedItems.Should().BeEmpty();
        order.RowState.Should().Be(RowState.Updated);
        col.Should().ContainSingle().Which.Should().BeSameAs(order);
    }

    // ===== EditModelCollection: Clear と削除追跡 =====

    [Fact(
        DisplayName = "Remove→Clear→Add: Clear は退避中の削除対象を削除前の状態へ戻してから追跡を捨てる"
    )]
    public void ClearはRemove退避中の要素を復元する()
    {
        var unchanged = LoadedOrder(1);
        var updated = LoadedOrder(2);
        updated.BindingMemo = "edited"; // Unchanged → Updated（削除前の状態）
        var col = new EditModelCollection<OrderEditModel> { unchanged, updated };

        col.Remove(unchanged);
        col.Remove(updated);
        unchanged.RowState.Should().Be(RowState.Removed);
        updated.RowState.Should().Be(RowState.Removed);

        col.Clear();

        // Clear は追跡を捨てる＝以後 UntrackRemoval が引き当てられないため、捨てる前に状態を戻す
        unchanged.RowState.Should().Be(RowState.Unchanged);
        updated.RowState.Should().Be(RowState.Updated);
        col.RemovedItems.Should().BeEmpty();

        // 復元済みなので、同じインスタンスを戻しても Removed のまま居座らない（＝保存で消えない）
        col.Add(unchanged);
        col.Add(updated);
        col.Should().HaveCount(2);
        unchanged.RowState.Should().Be(RowState.Unchanged);
        updated.RowState.Should().Be(RowState.Updated);
    }

    [Fact(DisplayName = "Clear: 追跡リセット・所有解除・位置通知は従来どおり")]
    public void Clearの既存挙動()
    {
        var customer = LoadedCustomer(orderCount: 2);
        var col = customer.Orders;
        var a = col[0];
        var b = col[1];
        var positionNotified = new List<string?>();

        col.Remove(a); // 退避中の要素も Clear で追跡ごと捨てられる
        col.RemovedItems.Should().ContainSingle();
        b.PropertyChanged += (_, e) => positionNotified.Add(e.PropertyName);

        col.Clear();

        col.Should().BeEmpty();
        col.RemovedItems.Should().BeEmpty();
        col.HasChanges.Should().BeFalse();
        // Clear された要素は所有・親参照とも解除される（退避中に外れた a は Remove 時点で解除済み）
        b.Owner.Should().BeNull();
        b.ParentModel.Should().BeNull();
        // 外された要素自身への位置通知は維持される
        positionNotified.Should().Contain(nameof(OrderEditModel.IndexInParent));
    }

    [Fact(DisplayName = "RemoveRange: 指定範囲を削除する")]
    public void RemoveRange()
    {
        var a = new OrderEditModel();
        var b = new OrderEditModel();
        var c = new OrderEditModel();
        var d = new OrderEditModel();
        var col = new EditModelCollection<OrderEditModel> { a, b, c, d };

        col.RemoveRange(1, 2); // b,c を削除

        col.Should().HaveCount(2);
        col[0].Should().BeSameAs(a);
        col[1].Should().BeSameAs(d);

        // 範囲外の指定は EditModelScenarioTests.Range（em-range）が確かめる
    }

    // ===== EditModelCollection: MoveTo =====

    [Fact(DisplayName = "MoveTo: 指定要素を指定位置へ移動、同位置・非所有は false")]
    public void MoveTo()
    {
        var a = new OrderEditModel();
        var b = new OrderEditModel();
        var c = new OrderEditModel();
        var col = new EditModelCollection<OrderEditModel> { a, b, c };

        col.MoveTo(c, 0).Should().BeTrue();
        col.IndexOf(c).Should().Be(0);
        col.IndexOf(a).Should().Be(1);
        col.IndexOf(b).Should().Be(2);

        col.MoveTo(c, 0).Should().BeFalse(); // 既に同位置
        col.MoveTo(new OrderEditModel(), 0).Should().BeFalse(); // 非所有
    }

    // ===== EditModelCollection: AcceptChanges / Validate / HasChanges =====

    [Fact(DisplayName = "コレクションの HasChanges/AcceptChanges: 要素変更を検出し受理で解消する")]
    public void コレクションのHasChangesとAcceptChanges()
    {
        var col = new EditModelCollection<OrderEditModel> { LoadedOrder(1), LoadedOrder(2) };
        col.HasChanges.Should().BeFalse();

        col[0].BindingMemo = "x";
        col.HasChanges.Should().BeTrue();

        col.AcceptChanges();

        col.HasChanges.Should().BeFalse();
        col[0].RowState.Should().Be(RowState.Unchanged);
    }

    [Fact(DisplayName = "コレクションの Validate: 全要素が有効なら true、1 つでも無効なら false")]
    public void コレクションのValidate()
    {
        var invalid = new EditModelCollection<OrderEditModel> { new OrderEditModel() };
        invalid.Validate().Should().BeFalse();

        var valid = new EditModelCollection<OrderEditModel> { LoadedOrder() };
        valid.Validate().Should().BeTrue();
    }
}
