using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using AwesomeAssertions;
using QuickER.Tests.TestSupport.ValuePools;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>入力の変換の結果の分類（生成の setter の腕）</summary>
internal enum HelperParityOutcome
{
    /// <summary>空欄（確定値は null・エラーなし）</summary>
    Blank,

    /// <summary>変換できた（確定値は null でない・エラーなし）</summary>
    Converted,

    /// <summary>変換のエラー（解析できない・値オブジェクトが断る）</summary>
    Error,
}

/// <summary>em-helper-parity の行の入力：同じ列へ、生成の setter と setter の助けで同じ入力を書く手順</summary>
/// <param name="Conversion">変換の種類（行 Id の前置き）</param>
/// <param name="Input">書く入力（値のプールの値）</param>
/// <param name="Column">入力の値の列の相（値のプールの観測に使う。長さを持つ列だけ）</param>
/// <param name="Outcome">生成の setter が通る腕</param>
/// <param name="Prior">先に書く変換できる入力（2 回目の手順で書く）</param>
/// <param name="Create">読み込んだ EditModel を作る</param>
/// <param name="WriteGenerated">生成の setter で書く</param>
/// <param name="WriteHelper">同じ列の入力のフィールドへ setter の助けで書く</param>
/// <param name="BindingPropertyName">列のバインディングのプロパティ名</param>
/// <param name="Binding">入力の文字列</param>
/// <param name="Confirmed">確定値</param>
/// <param name="State">行の状態</param>
internal sealed record EditModelHelperParityCase(
    string Conversion,
    PoolValue<string> Input,
    ValueColumn? Column,
    HelperParityOutcome Outcome,
    string Prior,
    Func<object> Create,
    Action<object, string> WriteGenerated,
    Action<object, string> WriteHelper,
    string BindingPropertyName,
    Func<object, string> Binding,
    Func<object, object?> Confirmed,
    Func<object, string> State
);

/// <summary>em-helper-parity の 1 つの列の探針（行の入力の、入力の値と腕を除いた部分）</summary>
/// <param name="Create">読み込んだ EditModel を作る</param>
/// <param name="WriteGenerated">生成の setter で書く</param>
/// <param name="WriteHelper">同じ列の入力のフィールドへ setter の助けで書く</param>
/// <param name="BindingPropertyName">列のバインディングのプロパティ名</param>
/// <param name="Binding">入力の文字列</param>
/// <param name="Confirmed">確定値</param>
/// <param name="State">行の状態</param>
internal sealed record HelperParityProbe(
    Func<object> Create,
    Action<object, string> WriteGenerated,
    Action<object, string> WriteHelper,
    string BindingPropertyName,
    Func<object, string> Binding,
    Func<object, object?> Confirmed,
    Func<object, string> State
);

/// <summary>em-helper-parity の入力の値と、生成の setter が通る腕</summary>
internal static class HelperParityPools
{
    /// <summary>入力の文字列のプール（<see cref="BindingInputPool.Around"/>）の値と腕</summary>
    /// <param name="valid">変換できる入力</param>
    /// <param name="unconvertible">変換できない ASCII の入力（どの入力も変換できる変換では null）</param>
    /// <param name="nonAsciiConverts">ASCII の外の文字だけの入力が変換できるか</param>
    public static IEnumerable<(PoolValue<string> Value, HelperParityOutcome Outcome)> Around(
        string valid,
        string? unconvertible,
        bool nonAsciiConverts
    ) =>
        BindingInputPool
            .Around(valid, unconvertible)
            .Select(value =>
                (
                    value,
                    value.Name switch
                    {
                        BindingInputPool.Empty
                        or BindingInputPool.Blank
                        or BindingInputPool.OtherWhitespaceBlank => HelperParityOutcome.Blank,
                        BindingInputPool.Valid
                        or BindingInputPool.Padded
                        or BindingInputPool.OtherWhitespacePadded => HelperParityOutcome.Converted,
                        BindingInputPool.NonAscii => nonAsciiConverts
                            ? HelperParityOutcome.Converted
                            : HelperParityOutcome.Error,
                        _ => HelperParityOutcome.Error,
                    }
                )
            );
}

/// <summary>em-helper-parity の手順：setter の助けが生成の setter と同じ状態・エラー・通知を作ることの照合</summary>
/// <remarks>
/// <para>
/// 3 つの手順を流す：読み込んだ EditModel へ入力を 1 回書く手順・変換できる入力を書いてから入力を書く手順（同じ値の書き直し・
/// 前後の空白の除去で等しくなる書き直し・確定値のある欄の空欄化・変換のエラーで確定値を保つ腕を通す）・入力を書いてから変換できる入力を書く手順
/// （変換のエラーと必須のエラーを外す腕を通す）。書くたびに検証（<c>Validate(false)</c>）を流して必須のエラーを付ける。
/// 書いた後と検証の後に、入力の文字列・確定値・その欄のエラー・エラーの有無・行の状態・その間の通知（プロパティの変更とエラーの変更）を 1 行に写し、
/// 2 つの書き方の行の並びが一致することを表明する。
/// </para>
/// <para>
/// 書き方の一致だけでは、両方が同じに誤っても通るので、生成の setter が行の宣言した腕（<see cref="HelperParityOutcome"/>）を
/// 通ったことも表明する（腕を通らない行は、その腕の一致を見ていない）。
/// </para>
/// </remarks>
internal static class EditModelHelperParity
{
    /// <summary>行を流す</summary>
    /// <param name="input">行の入力</param>
    public static void Run(EditModelHelperParityCase input)
    {
        foreach (
            var steps in new[]
            {
                new[] { input.Input.Value },
                [input.Prior, input.Input.Value],
                [input.Input.Value, input.Prior],
            }
        )
        {
            var generated = Trace(input, input.WriteGenerated, steps);
            var helper = Trace(input, input.WriteHelper, steps);

            helper
                .Should()
                .Equal(
                    generated,
                    $"setter の助けは生成の setter と同じ結果を作る（手順 {string.Join(" -> ", steps.Select(Quote))}）"
                );
        }

        var model = input.Create();
        input.WriteGenerated(model, input.Input.Value);
        var errors = ErrorsOf(model, input.BindingPropertyName);
        var confirmed = input.Confirmed(model);

        switch (input.Outcome)
        {
            case HelperParityOutcome.Blank:
                confirmed.Should().BeNull("空欄は確定値を null にする");
                errors.Should().BeEmpty("空欄は変換のエラーにしない");
                break;

            case HelperParityOutcome.Converted:
                confirmed.Should().NotBeNull("変換できた入力は確定値になる");
                errors.Should().BeEmpty("変換できた入力はエラーにしない");
                break;

            default:
                errors.Should().NotBeEmpty("変換できない入力は変換のエラーになる");
                break;
        }
    }

    /// <summary>手順を流し、書くたびの状態を 1 行ずつ返す</summary>
    private static List<string> Trace(
        EditModelHelperParityCase input,
        Action<object, string> write,
        IReadOnlyList<string> steps
    )
    {
        var model = input.Create();
        var notified = new List<string>();
        ((INotifyPropertyChanged)model).PropertyChanged += (_, e) =>
            notified.Add(e.PropertyName ?? string.Empty);
        ((INotifyDataErrorInfo)model).ErrorsChanged += (_, e) =>
            notified.Add("errors:" + e.PropertyName);
        var lines = new List<string>();

        var validate = model.GetType().GetMethod("Validate", [typeof(bool)])!;

        foreach (var step in steps)
        {
            notified.Clear();
            write(model, step);
            lines.Add("write " + Snapshot(input, model, notified));

            // 書いた後の検証は必須のエラーを付けるので、次の書き込みが必須の枠を外す腕（値が入った）と保つ腕（空欄）を通る
            notified.Clear();
            var valid = (bool)validate.Invoke(model, [false])!;
            lines.Add($"validate={valid} " + Snapshot(input, model, notified));
        }

        return lines;
    }

    /// <summary>EditModel の状態の 1 行</summary>
    private static string Snapshot(
        EditModelHelperParityCase input,
        object model,
        IReadOnlyList<string> notified
    ) =>
        $"binding={Quote(input.Binding(model))} confirmed={Render(input.Confirmed(model))} "
        + $"errors=[{string.Join(" | ", ErrorsOf(model, input.BindingPropertyName))}] "
        + $"hasErrors={((INotifyDataErrorInfo)model).HasErrors} state={input.State(model)} "
        + $"notified=[{string.Join(",", notified)}]";

    /// <summary>欄のエラーの文言</summary>
    private static List<string> ErrorsOf(object model, string bindingPropertyName) =>
        [
            .. ((INotifyDataErrorInfo)model)
                .GetErrors(bindingPropertyName)
                .Cast<object>()
                .Select(error => error?.ToString() ?? "null"),
        ];

    /// <summary>確定値の表記（型名つき・値オブジェクトは中の値・日時は往復の書式・バイト列は 16 進）</summary>
    private static string Render(object? value) =>
        value switch
        {
            null => "null",
            _ when value.GetType().Name.EndsWith("Value", StringComparison.Ordinal)
                    && value.GetType().GetProperty("Value") is { } inner => value.GetType().Name
                + "("
                + Render(inner.GetValue(value))
                + ")",
            byte[] bytes => "byte[]:" + Convert.ToHexString(bytes),
            DateTime dateTime => "DateTime:"
                + dateTime.ToString("O", CultureInfo.InvariantCulture)
                + ":"
                + dateTime.Kind,
            IFormattable formattable => value.GetType().Name
                + ":"
                + formattable.ToString(null, CultureInfo.InvariantCulture),
            IEnumerable sequence when value is not string => value.GetType().Name
                + ":["
                + string.Join(",", sequence.Cast<object?>().Select(Render))
                + "]",
            _ => value.GetType().Name + ":" + value,
        };

    /// <summary>入力の表記（制御文字・空白類を見分けられるようにエスケープする）</summary>
    private static string Quote(string text) =>
        "\""
        + string.Concat(
            text.Select(c =>
                c is < ' ' or (>= '\u007f' and <= '\u00a0') || char.IsWhiteSpace(c) && c != ' '
                    ? $"\\u{(int)c:x4}"
                    : c.ToString()
            )
        )
        + "\"";
}
