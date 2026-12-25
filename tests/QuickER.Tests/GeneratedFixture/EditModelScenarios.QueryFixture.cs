using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using AwesomeAssertions;
using Xunit;

namespace QuickER.Tests.GeneratedQueryFixture;

/// <summary>
/// EditModel の重複エラー（<c>QueryFixture.g.cs</c> の orders）のうち、同じ関数・同じ準備で入力と期待だけが違うものを、
/// 決まった形のシナリオの表で確かめる（実 DB を使わない・CI 常時実行）
/// </summary>
/// <remarks>
/// <para>
/// 表は 2 つ＝em-sibling（コレクション内の重複の検出と、行と列ごとのエラーの件数。比較子を差し替えた行を含む）・
/// em-db-error（確定値の編集で DB 照合の重複エラーが取り下げられる）。ほかに em-parent（一緒に読んだ親参照の共有）・em-ring（自己参照の輪の読み込みと断り）と
/// em-repository-check（Repository へ問い合わせる参照チェックの保存先の値と照会しない行）の手順の行を流す。
/// 手順のシナリオは <see cref="EditModelUniquenessTests"/> に残している。
/// </para>
/// <para>
/// em-sibling の行には、プロセス全体の比較子（<c>EditModelUniquenessValidator.ValueComparer</c>）を変えて戻す行がある。
/// 変えている間に同じフィクスチャの EditModel を検証するほかのテストが走ると結果が変わるので、このクラスは
/// 並列に走らないコレクションに入れる。
/// </para>
/// </remarks>
[Collection(TestSupport.ProcessWideSettingTestCollection.Name)]
public sealed class EditModelScenarioTests
{
    /// <summary>em-sibling の行の Id</summary>
    public static TheoryData<string> SiblingIds => EditModelScenarioRows.Siblings.Ids();

    /// <summary>em-db-error の行の Id</summary>
    public static TheoryData<string> DbErrorIds => EditModelScenarioRows.DbErrors.Ids();

    [Theory(DisplayName = "[EM] コレクション内の重複が期待の行と列へ登録される")]
    [MemberData(nameof(SiblingIds))]
    public void Sibling(string id)
    {
        var input = EditModelScenarioRows.Siblings[id].Input;

        // 元のコレクション初期化子と同じく Add で 1 行ずつ入れる
        var collection = new EditModelCollection<OrderEditModel>();

        foreach (var order in input.Orders)
        {
            collection.Add(
                EditModelUniquenessTests.NewOrder(
                    order.OrderId,
                    order.CustomerId,
                    order.Amount,
                    order.Memo
                )
            );
        }

        if (input.RemovedIndex is { } removedIndex)
        {
            collection[removedIndex].MarkRemoved();
        }

        if (input.Comparer?.PerModel is { } select)
        {
            // 比較子は削除対象でない先頭の要素から読まれる（制約と同じ）ので、全要素に同じ選び方を持たせる
            foreach (var order in collection)
            {
                order.UniquenessComparerSelector = select;
            }
        }

        var original = EditModelUniquenessValidator.ValueComparer;

        try
        {
            if (input.Comparer?.Global is { } global)
            {
                EditModelUniquenessValidator.ValueComparer = global;

                if (input.Comparer.RestoreBeforeValidate)
                {
                    EditModelUniquenessValidator.ValueComparer = original;
                }
            }

            collection.Validate().Should().Be(input.ExpectedValid);
        }
        finally
        {
            EditModelUniquenessValidator.ValueComparer = original;
        }

        foreach (var expected in input.ExpectedErrors)
        {
            EditModelUniquenessTests
                .GetErrors(collection[expected.Index], expected.Property)
                .Should()
                .HaveCount(
                    expected.Count,
                    $"{expected.Index} 行目の {expected.Property} のエラーの件数"
                );
        }
    }

    /// <summary>em-parent の行の Id</summary>
    public static TheoryData<string> ParentIds => EditModelScenarioRows.Parents.Ids();

    [Theory(
        DisplayName = "[EM] 一緒に読んだ親参照は 1 回の読み込みで共有され、子の保存は親を書かない"
    )]
    [MemberData(nameof(ParentIds))]
    public void Parent(string id) => EditModelScenarioRows.Parents[id].Input.Run();

    /// <summary>em-ring の行の Id</summary>
    public static TheoryData<string> RingIds => EditModelScenarioRows.Rings.Ids();

    [Theory(
        DisplayName = "[EM] 自己参照の輪は木で止まるように読み込み、行を自分の下へ入れる手は入れる時点で断る"
    )]
    [MemberData(nameof(RingIds))]
    public Task Ring(string id) => EditModelScenarioRows.Rings[id].Input.Run();

    /// <summary>em-saved-rows の行の Id</summary>
    public static TheoryData<string> SavedRowsIds => EditModelScenarioRows.SavedRows.Ids();

    [Theory(
        DisplayName = "[EM] 受け入れは保存に入った行だけを決着させ、親の間を移した行は消さずに更新する"
    )]
    [MemberData(nameof(SavedRowsIds))]
    public Task SavedRows(string id) => EditModelScenarioRows.SavedRows[id].Input.Run();

    /// <summary>em-notify の行の Id</summary>
    public static TheoryData<string> NotificationIds => EditModelScenarioRows.Notifications.Ids();

    [Theory(DisplayName = "[EM] 名前を省いた通知の補助は、呼んだメンバーの名前で通知する")]
    [MemberData(nameof(NotificationIds))]
    public void Notification(string id) => EditModelScenarioRows.Notifications[id].Input.Run();

    /// <summary>em-display の行の Id</summary>
    public static TheoryData<string> DisplayIds => EditModelScenarioRows.Displays.Ids();

    [Theory(
        DisplayName = "[EM] 表示用の変換は外部キーが合う親参照だけを書き、1 回の変換で同じ行を 1 つの Entity にする"
    )]
    [MemberData(nameof(DisplayIds))]
    public void Display(string id) => EditModelScenarioRows.Displays[id].Input.Run();

    /// <summary>em-repository-check の行の Id</summary>
    public static TheoryData<string> RepositoryCheckIds =>
        EditModelScenarioRows.RepositoryChecks.Ids();

    [Theory(
        DisplayName = "[EM] 参照チェックは保存先の行の値で照会し、保存先の行の無い EditModel では照会しない"
    )]
    [MemberData(nameof(RepositoryCheckIds))]
    public Task RepositoryCheck(string id) =>
        EditModelScenarioRows.RepositoryChecks[id].Input.Run(new EditModelRepositoryCheckWorld());

    [Theory(DisplayName = "[EM] 確定値を編集すると DB 由来の重複エラーが取り下げられる")]
    [MemberData(nameof(DbErrorIds))]
    public void DbError(string id)
    {
        var input = EditModelScenarioRows.DbErrors[id].Input;

        var model = EditModelUniquenessTests.NewOrder(10, 1, 100m, "apple pie");

        model.SetDuplicateError(
            input.ErrorProperty,
            "already used in the database",
            DuplicateErrorSource.Database
        );

        if (input.CheckValidity)
        {
            model.HasErrors.Should().BeTrue();
            model.Validate().Should().BeFalse();
        }

        input.Edit(model);

        EditModelUniquenessTests.GetErrors(model, input.ErrorProperty).Should().BeEmpty();
        model.HasErrors.Should().BeFalse();

        if (input.CheckValidity)
        {
            model.Validate().Should().BeTrue("値が変われば DB 突合の結論は持ち越さない");
        }
    }
}

/// <summary>注文 EditModel の入力（必須項目はすべて埋める）</summary>
internal sealed record EditModelOrderSpec(int OrderId, int CustomerId, decimal Amount, string Memo);

/// <summary>行と列ごとのエラーの件数の期待</summary>
/// <param name="Index">コレクションの何行目か</param>
/// <param name="Property">エラーを引くプロパティ名</param>
/// <param name="Count">エラーの件数（1＝元の ContainSingle・0＝元の BeEmpty）</param>
internal sealed record EditModelErrorCount(int Index, string Property, int Count);

/// <summary>em-sibling の行の入力</summary>
/// <param name="Orders">コレクションへ入れる注文</param>
/// <param name="RemovedIndex">Validate の前に削除マークする行。null はしない</param>
/// <param name="ExpectedValid">コレクションの Validate の戻り値</param>
/// <param name="ExpectedErrors">行と列ごとのエラーの件数</param>
/// <param name="Comparer">比較子の差し替え。null は差し替えない（既定の構造の等価）</param>
internal sealed record EditModelSiblingCase(
    EditModelOrderSpec[] Orders,
    int? RemovedIndex,
    bool ExpectedValid,
    EditModelErrorCount[] ExpectedErrors,
    EditModelSiblingComparer? Comparer = null
);

/// <summary>em-sibling の行の比較子の差し替え</summary>
/// <param name="Global">プロセス全体の比較子（<c>EditModelUniquenessValidator.ValueComparer</c>）。null は変えない</param>
/// <param name="PerModel">EditModel の上書き（<c>GetUniquenessValueComparer</c>）が返す比較子の選び方。null は上書きしない</param>
/// <param name="RestoreBeforeValidate">全体の比較子を設定した後、検証の前に元へ戻すか（戻すと元の挙動になることを見る）</param>
internal sealed record EditModelSiblingComparer(
    IEqualityComparer<object?>? Global = null,
    Func<EditModelUniquenessConstraint, int, IEqualityComparer<object?>?>? PerModel = null,
    bool RestoreBeforeValidate = false
);

/// <summary>
/// decimal（decimal の値オブジェクトは中身）を整数部で比べ、それ以外の値を構造の等価で比べる比較子（複数列の制約で、全列が比較子の下で一致したときだけ
/// 重複になることを見るためのテスト用）
/// </summary>
internal sealed class IntegralPartDecimalComparer : IEqualityComparer<object?>
{
    /// <summary>共有のインスタンス</summary>
    public static readonly IntegralPartDecimalComparer Instance = new();

    /// <inheritdoc />
    public new bool Equals(object? x, object? y) =>
        Underlying(x) is decimal left && Underlying(y) is decimal right
            ? decimal.Truncate(left) == decimal.Truncate(right)
            : StructuralComparisons.StructuralEqualityComparer.Equals(x, y);

    /// <inheritdoc />
    public int GetHashCode(object? obj) =>
        Underlying(obj) is decimal value
            ? decimal.Truncate(value).GetHashCode()
            : StructuralComparisons.StructuralEqualityComparer.GetHashCode(obj!);

    /// <summary>値オブジェクトなら中身、それ以外はそのままの値</summary>
    private static object? Underlying(object? value) =>
        value is IValueObjectCore valueObject ? valueObject.UnderlyingValue : value;
}

/// <summary>
/// <see cref="OrderEditModel"/> の比較子の上書き（テスト用）。選び方を持たない既定では基底（全体の比較子）へ任せるので、
/// ほかのテストの振る舞いは変わらない
/// </summary>
public sealed partial class OrderEditModel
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

/// <summary>em-db-error の行の入力</summary>
/// <param name="ErrorProperty">DB 照合の重複エラーを載せるプロパティ名</param>
/// <param name="Edit">確定値を変える編集（バインディング経由）</param>
/// <param name="CheckValidity">編集の前後の HasErrors・Validate も確かめるか</param>
internal sealed record EditModelDbErrorCase(
    string ErrorProperty,
    Action<OrderEditModel> Edit,
    bool CheckValidity
);
