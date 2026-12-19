using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using Xunit;

namespace QuickER.Tests.GeneratedRemoteContractFixture;

/// <summary>
/// 生成コードのメッセージ・表示名カスタマイズ機構（一括＝static Func 差し替え／個別＝差し替えた Func の中で
/// プロパティ名・表示名を見て分岐）を固定フィクスチャ上で検証する
/// </summary>
/// <remarks>
/// <para>
/// 対象はリモート契約フィクスチャ（GeneratedRemoteContractFixture 名前空間）。この名前空間の static クラス
/// （EditModelMessages / GeneratedDisplayNames / ValueObjectValidationMessages）や既定文言を照合する他テストは
/// 存在しない（RemoteContractRuntimeTests は DB 面のみ）ため、static 差し替えや partial フックの常設実装が
/// 並列実行中の他テストへ干渉しない（フィクスチャごとに static クラスの複製を持つ名前空間分離を利用。
/// try/finally 復元だけでは xUnit のクラス並列実行の窓を塞げないため、この分離が本質的な安全策）。
/// </para>
/// <para>
/// static 差し替えテストは同一クラス内（xUnit はクラス内を直列実行）に集約し、finally で必ず既定へ復元する。
/// </para>
/// </remarks>
public class MessageCustomizationHookTests
{
    /// <summary>EditModelMessages.Required の一括差し替えが必須エラーへ反映される</summary>
    [Fact(DisplayName = "EditModelMessages.Required の差し替えが必須メッセージへ反映される")]
    public void RequiredMessage_Replacement_IsReflected()
    {
        var original = EditModelMessages.Required;
        EditModelMessages.Required = static (_, displayName) => $"{displayName} を入力してください";

        try
        {
            var model = new CustomerEditModel();

            model.Validate(includeChildren: false).Should().BeFalse();

            GetErrors(model, nameof(CustomerEditModel.BindingName))
                .Should()
                .ContainSingle()
                .Which.Should()
                .Be("Name を入力してください");
        }
        finally
        {
            EditModelMessages.Required = original;
        }
    }

    /// <summary>EditModelMessages.ParseFailed の一括差し替えが変換エラーへ反映される（表示名も文面へ使える）</summary>
    [Fact(DisplayName = "EditModelMessages.ParseFailed の差し替えが変換メッセージへ反映される")]
    public void ParseFailedMessage_Replacement_IsReflected()
    {
        var original = EditModelMessages.ParseFailed;
        EditModelMessages.ParseFailed = static (_, displayName, inputValue, typeName) =>
            $"{displayName}: '{inputValue}' は {typeName} として解釈できません";

        try
        {
            var model = new OrderEditModel();

            // OrderId は int 変換列。変換失敗はセッターで即エラー登録される
            model.BindingOrderId = "abc";

            GetErrors(model, nameof(OrderEditModel.BindingOrderId))
                .Should()
                .ContainSingle()
                .Which.Should()
                .Be("OrderId: 'abc' は int として解釈できません");
        }
        finally
        {
            EditModelMessages.ParseFailed = original;
        }
    }

    /// <summary>EditModelMessages.JoinValueObjectErrors の一括差し替えが VO 検証エラーの連結へ反映される</summary>
    [Fact(
        DisplayName = "EditModelMessages.JoinValueObjectErrors の差し替えが VO エラー表示へ反映される"
    )]
    public void JoinValueObjectErrors_Replacement_IsReflected()
    {
        var original = EditModelMessages.JoinValueObjectErrors;
        EditModelMessages.JoinValueObjectErrors = static errors =>
            $"{errors.Count} 件: {errors[0]}";

        try
        {
            var model = new CustomerEditModel();

            // NameValue は最大長 50。超過入力で VO 検証エラーが連結 Func を通って登録される
            model.BindingName = new string('a', 51);

            GetErrors(model, nameof(CustomerEditModel.BindingName))
                .Should()
                .ContainSingle()
                .Which.Should()
                .Be("1 件: Enter at most 50 characters. (currently 51 characters)");
        }
        finally
        {
            EditModelMessages.JoinValueObjectErrors = original;
        }
    }

    /// <summary>GeneratedDisplayNames.Resolve の一括差し替えが VO・Entity・必須メッセージの表示名へ反映される</summary>
    [Fact(DisplayName = "GeneratedDisplayNames.Resolve の差し替えが全表示名へ反映される")]
    public void DisplayNameResolver_Replacement_IsReflected()
    {
        var original = GeneratedDisplayNames.Resolve;

        // 「Description を使わない」切替と同型のポリシー差し替え（ここでは判別しやすい装飾に置換）
        GeneratedDisplayNames.Resolve = static (memberName, _) => $"[{memberName}]";

        try
        {
            // VO の静的 DisplayName
            NameValue.DisplayName.Should().Be("[Name]");

            // Entity の DisplayName（Description なし＝基底のクラス名フォールバックも Resolve を通る）
            new CustomerEntity()
                .DisplayName.Should()
                .Be("[CustomerEntity]");

            // EditModel の必須メッセージへも表示名経由で反映される
            var model = new CustomerEditModel();

            model.Validate(includeChildren: false).Should().BeFalse();

            GetErrors(model, nameof(CustomerEditModel.BindingName))
                .Should()
                .ContainSingle()
                .Which.Should()
                .Be("'[Name]' is required.");
        }
        finally
        {
            GeneratedDisplayNames.Resolve = original;
        }
    }

    /// <summary>ValueObjectValidationMessages の一括差し替えが VO 検証エラーへ反映される</summary>
    [Fact(
        DisplayName = "ValueObjectValidationMessages.MaxLengthExceeded の差し替えが VO エラーへ反映される"
    )]
    public void ValueObjectMessage_Replacement_IsReflected()
    {
        var original = ValueObjectValidationMessages.MaxLengthExceeded;
        ValueObjectValidationMessages.MaxLengthExceeded = static (_, maxLength, actualLength) =>
            $"{maxLength} 文字以内で入力してください（現在 {actualLength} 文字）";

        try
        {
            NameValue.TryCreate(new string('a', 51), out _, out var errors).Should().BeFalse();

            errors
                .Should()
                .ContainSingle()
                .Which.Should()
                .Be("50 文字以内で入力してください（現在 51 文字）");
        }
        finally
        {
            ValueObjectValidationMessages.MaxLengthExceeded = original;
        }
    }

    /// <summary>ASCII の印字可能な文字とパターンの規則の文言の差し替えが届き、パターンの文言はリゾルバがパターンで分けられる</summary>
    [Fact(
        DisplayName = "InvalidAsciiVisibleCharacters と PatternMismatch の差し替えが届き、PatternMismatch はパターンを受ける"
    )]
    public void AsciiVisibleAndPatternMessages_Replacement_IsReflected()
    {
        var originalAscii = ValueObjectValidationMessages.InvalidAsciiVisibleCharacters;
        var originalPattern = ValueObjectValidationMessages.PatternMismatch;
        var codePattern = new System.Text.RegularExpressions.Regex("^[A-Z]{2}$");
        var otherPattern = new System.Text.RegularExpressions.Regex("^[0-9]{2}$");
        ValueObjectValidationMessages.InvalidAsciiVisibleCharacters = static displayName =>
            $"{displayName}: 半角の英数字と記号で入力してください";
        ValueObjectValidationMessages.PatternMismatch = (displayName, pattern) =>
            ReferenceEquals(pattern, codePattern)
                ? $"{displayName}: 英大文字 2 文字で入力してください"
                : $"{displayName}: 形式が違います";

        try
        {
            List<string>? errors = null;

            ValueObjectStringRules.ValidateAsciiVisible("a b", "Code", ref errors);
            ValueObjectStringRules.ValidatePattern("ab", codePattern, "Code", ref errors);
            ValueObjectStringRules.ValidatePattern("ab", otherPattern, "Code", ref errors);

            errors
                .Should()
                .Equal(
                    "Code: 半角の英数字と記号で入力してください",
                    "Code: 英大文字 2 文字で入力してください",
                    "Code: 形式が違います"
                );
        }
        finally
        {
            ValueObjectValidationMessages.InvalidAsciiVisibleCharacters = originalAscii;
            ValueObjectValidationMessages.PatternMismatch = originalPattern;
        }
    }

    /// <summary>必須メッセージの個別差し替えは、リゾルバが受け取るプロパティ名で分岐して行う（列ごとの partial フックの後継レシピ）</summary>
    /// <remarks>
    /// 分岐の照合先を <c>nameof(CustomerEditModel.CustomerId)</c> にすると、そのプロパティが消えた時点でコンパイルエラーになる
    /// （文字列リテラルで書くと黙って一致しなくなる）。表示名は列の説明で変わり得るので、安定キーはプロパティ名の側にある。
    /// </remarks>
    [Fact(DisplayName = "Required はプロパティ名で分岐して対象列のみ差し替えできる")]
    public void RequiredMessage_CanBranchOnPropertyName()
    {
        var original = EditModelMessages.Required;
        EditModelMessages.Required = static (propertyName, displayName) =>
            propertyName == nameof(CustomerEditModel.CustomerId)
                ? MessageCustomizationHookConstants.CustomerIdRequiredMessage
                : $"'{displayName}' is required.";

        try
        {
            var model = new CustomerEditModel();

            model.Validate(includeChildren: false).Should().BeFalse();

            GetErrors(model, nameof(CustomerEditModel.BindingCustomerId))
                .Should()
                .ContainSingle()
                .Which.Should()
                .Be(MessageCustomizationHookConstants.CustomerIdRequiredMessage);

            // 対象外の Name は既定文言のまま（分岐が全域へ漏れていないことの裏取り）
            GetErrors(model, nameof(CustomerEditModel.BindingName))
                .Should()
                .ContainSingle()
                .Which.Should()
                .Be("'Name' is required.");
        }
        finally
        {
            EditModelMessages.Required = original;
        }
    }

    /// <summary>変換メッセージの個別差し替えも、リゾルバが受け取るプロパティ名で分岐して行う</summary>
    [Fact(DisplayName = "ParseFailed はプロパティ名で分岐して対象列のみ加工できる")]
    public void ParseFailedMessage_CanBranchOnPropertyName()
    {
        var original = EditModelMessages.ParseFailed;
        EditModelMessages.ParseFailed = static (propertyName, _, inputValue, typeName) =>
            $"'{inputValue}' cannot be converted to {typeName}."
            + (
                propertyName == nameof(OrderEditModel.Amount)
                    ? MessageCustomizationHookConstants.ParseSuffix
                    : string.Empty
            );

        try
        {
            var model = new OrderEditModel();

            model.BindingAmount = "abc";

            GetErrors(model, nameof(OrderEditModel.BindingAmount))
                .Should()
                .ContainSingle()
                .Which.Should()
                .Be(
                    $"'abc' cannot be converted to decimal.{MessageCustomizationHookConstants.ParseSuffix}"
                );

            // 対象外の OrderId は既定文言のまま
            model.BindingOrderId = "abc";

            GetErrors(model, nameof(OrderEditModel.BindingOrderId))
                .Should()
                .ContainSingle()
                .Which.Should()
                .Be("'abc' cannot be converted to int.");
        }
        finally
        {
            EditModelMessages.ParseFailed = original;
        }
    }

    /// <summary>EditModelMessages.DuplicateValue の一括差し替えが重複エラーへ反映される（表示名列挙を受け取る）</summary>
    [Fact(DisplayName = "EditModelMessages.DuplicateValue の差し替えが重複メッセージへ反映される")]
    public void DuplicateValueMessage_Replacement_IsReflected()
    {
        var original = EditModelMessages.DuplicateValue;
        EditModelMessages.DuplicateValue = static (_, displayNames) =>
            $"{string.Join("・", displayNames)} が重複しています";

        try
        {
            var collection = new EditModelCollection<OrderEditModel>
            {
                NewOrderEditModel(10, 1, 100m, "apple pie"),
                NewOrderEditModel(11, 1, 100m, "banana"),
            };

            collection.Validate().Should().BeFalse();

            GetErrors(collection[0], nameof(OrderEditModel.BindingAmount))
                .Should()
                .ContainSingle()
                .Which.Should()
                .Be("CustomerId・Amount が重複しています");
        }
        finally
        {
            EditModelMessages.DuplicateValue = original;
        }
    }

    /// <summary>重複メッセージの個別差し替えは、リゾルバが受け取る構成列のプロパティ名で分岐して行う</summary>
    [Fact(DisplayName = "DuplicateValue は構成列で分岐して対象制約のみ差し替えできる")]
    public void DuplicateValueMessage_CanBranchOnPropertyNames()
    {
        var original = EditModelMessages.DuplicateValue;
        EditModelMessages.DuplicateValue = static (propertyNames, displayNames) =>
            propertyNames.Count == 1 && propertyNames[0] == nameof(OrderEditModel.Memo)
                ? MessageCustomizationHookConstants.DuplicateMemoMessage
                : $"'{string.Join(", ", displayNames)}' is already used.";

        try
        {
            // 単一列制約（Memo）の重複＝分岐が固定文言へ差し替える
            var memoDuplicates = new EditModelCollection<OrderEditModel>
            {
                NewOrderEditModel(10, 1, 100m, "apple pie"),
                NewOrderEditModel(11, 2, 50m, "apple pie"),
            };

            memoDuplicates.Validate().Should().BeFalse();

            GetErrors(memoDuplicates[0], nameof(OrderEditModel.BindingMemo))
                .Should()
                .ContainSingle()
                .Which.Should()
                .Be(MessageCustomizationHookConstants.DuplicateMemoMessage);

            // 対象外の複合制約は既定文言のまま
            var compositeDuplicates = new EditModelCollection<OrderEditModel>
            {
                NewOrderEditModel(10, 1, 100m, "apple pie"),
                NewOrderEditModel(11, 1, 100m, "banana"),
            };

            compositeDuplicates.Validate().Should().BeFalse();

            GetErrors(compositeDuplicates[0], nameof(OrderEditModel.BindingAmount))
                .Should()
                .ContainSingle()
                .Which.Should()
                .Be("'CustomerId, Amount' is already used.");
        }
        finally
        {
            EditModelMessages.DuplicateValue = original;
        }
    }

    /// <summary>重複検証用に入力済みの注文 EditModel を組み立てる</summary>
    private static OrderEditModel NewOrderEditModel(
        int orderId,
        int customerId,
        decimal amount,
        string memo
    ) =>
        new()
        {
            BindingOrderId = orderId.ToString(),
            BindingCustomerId = customerId.ToString(),
            BindingAmount = amount.ToString(),
            BindingMemo = memo,
        };

    /// <summary>VO 個別の文言は、リゾルバが受け取る表示名で分岐して差し替える（VO ごとの partial フックの後継レシピ）</summary>
    /// <remarks>
    /// 分岐の照合先を <c>MemoValue.DisplayName</c> にすると、列がリネームされて表示名が変わっても分岐は追従し、
    /// VO 型ごと消えればコンパイルエラーになる（文字列リテラルで書くと黙って一致しなくなる）。
    /// </remarks>
    [Fact(DisplayName = "ValueRequired は表示名で分岐して対象 VO のみ差し替えできる")]
    public void ValueRequiredMessage_CanBranchOnDisplayName()
    {
        var original = ValueObjectValidationMessages.ValueRequired;
        ValueObjectValidationMessages.ValueRequired = static displayName =>
            displayName == MemoValue.DisplayName
                ? MessageCustomizationHookConstants.MemoRequiredMessage
                : "A value is required.";

        try
        {
            MemoValue.TryCreate(null!, out _, out var errors).Should().BeFalse();

            errors
                .Should()
                .ContainSingle()
                .Which.Should()
                .Be(MessageCustomizationHookConstants.MemoRequiredMessage);

            // 対象外の VO は既定文言のまま（分岐が全域へ漏れていないことの裏取り）
            NameValue.TryCreate(null!, out _, out var otherErrors).Should().BeFalse();

            otherErrors.Should().ContainSingle().Which.Should().Be("A value is required.");
        }
        finally
        {
            ValueObjectValidationMessages.ValueRequired = original;
        }
    }

    /// <summary>
    /// setter の助けの解析できない入力の文言は、生成の setter と同じ確定値のプロパティ名・表示名・入力・型名で EditModelMessages.ParseFailed を呼ぶ
    /// （既定の文言はプロパティ名と表示名を出さないので、差し替えた文言で引数を見る）
    /// </summary>
    [Fact(DisplayName = "setter の助けの変換の文言は生成の setter と同じ引数で ParseFailed を呼ぶ")]
    public void HelperParseFailed_PassesSameArgumentsAsGeneratedSetter()
    {
        var originalParseFailed = EditModelMessages.ParseFailed;
        var originalResolve = GeneratedDisplayNames.Resolve;
        EditModelMessages.ParseFailed = static (propertyName, displayName, inputValue, typeName) =>
            $"{propertyName}|{displayName}|{inputValue}|{typeName}";
        GeneratedDisplayNames.Resolve = static (memberName, _) => $"[{memberName}]";

        try
        {
            var generated = new OrderEditModel();
            var helper = new OrderEditModel();

            generated.BindingOrderId = "abc";
            helper.WriteOrderIdByHelper("abc");

            GetErrors(helper, nameof(OrderEditModel.BindingOrderId))
                .Should()
                .Equal(GetErrors(generated, nameof(OrderEditModel.BindingOrderId)))
                .And.ContainSingle()
                .Which.Should()
                .Be("OrderId|[OrderId]|abc|int");
        }
        finally
        {
            EditModelMessages.ParseFailed = originalParseFailed;
            GeneratedDisplayNames.Resolve = originalResolve;
        }
    }

    /// <summary>エラーメッセージ一覧を文字列で取得する</summary>
    private static System.Collections.Generic.List<string> GetErrors(
        EditModelBaseCore model,
        string propertyName
    ) => ((IEnumerable)model.GetErrors(propertyName)).Cast<string>().ToList();
}

/// <summary>テストで期待する差し替え文言を 1 か所に定義する（差し替えた Func とアサートで共有）</summary>
internal static class MessageCustomizationHookConstants
{
    /// <summary>CustomerEditModel.CustomerId の必須エラーへ差し替える文言</summary>
    public const string CustomerIdRequiredMessage = "顧客 ID は必須です";

    /// <summary>OrderEditModel.Amount の変換エラーへ足す接尾辞</summary>
    public const string ParseSuffix = " (例: 1234.56)";

    /// <summary>MemoValue の null エラーへ差し替える文言</summary>
    public const string MemoRequiredMessage = "メモには null を渡せません";

    /// <summary>OrderEditModel.Memo の重複エラーへ差し替える文言</summary>
    public const string DuplicateMemoMessage = "そのメモは既に使われています";
}

/// <summary>OrderEditModel の setter の助けの探針（生成の列の入力のフィールドへ書く）</summary>
public sealed partial class OrderEditModel
{
    /// <summary>OrderId を SetParsedValueObjectInput で書く</summary>
    internal void WriteOrderIdByHelper(string value) =>
        SetParsedValueObjectInput<OrderIdValue, int>(
            ref _bindingOrderId,
            value,
            nameof(BindingOrderId)
        );
}
