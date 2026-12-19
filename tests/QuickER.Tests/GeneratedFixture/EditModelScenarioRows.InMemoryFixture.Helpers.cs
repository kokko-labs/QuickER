using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using QuickER.Tests.GeneratedFixture;
using QuickER.Tests.TestSupport.Engines;
using QuickER.Tests.TestSupport.ValuePools;

namespace QuickER.Tests.GeneratedInMemoryFixture;

/// <summary>
/// em-helper-parity（値オブジェクトでない 3 つの変換）：setter の助け（<c>SetTextInput</c>・<c>SetParsedInput</c>・<c>SetBinaryInput</c>）が、
/// 同じ列の生成の setter と同じ確定値・入力・エラー・通知を作る
/// </summary>
/// <remarks>
/// 助けは生成の列の入力のフィールドとバインディングのプロパティ名で呼ぶ（<see cref="BlankProbeEditModel"/>・<see cref="BlankCodeEditModel"/> の下の partial）。
/// 列の表の項目・表示名・変換のエラーの文言の引数が同じ列のものになるので、生成の setter と結果がそろわなければ助けの誤り。
/// 入力は値のプール（<see cref="BindingInputPool"/> と型の値のプール）から引く。
/// </remarks>
internal static partial class EditModelScenarioRows
{
    /// <summary>em-helper-parity：値オブジェクトでない 3 つの変換の助けと生成の setter の一致</summary>
    internal static ScenarioTable<EditModelHelperParityCase> HelperParities =>
        new(EngineIds.GeneratedRuntime, HelperParityRows());

    /// <summary>行の入力（値のプールの観測にも使う）</summary>
    internal static IEnumerable<EditModelHelperParityCase> HelperParityInputs() =>
        HelperParityRows().Select(row => row.Input);

    private static IEnumerable<ScenarioRow<EditModelHelperParityCase>> HelperParityRows()
    {
        var text = Probe<BlankCodeEditModel>(
            BuildLoadedCode,
            (model, value) => model.BindingLabel = value,
            (model, value) => model.WriteLabelByHelper(value),
            nameof(BlankCodeEditModel.BindingLabel),
            model => model.BindingLabel,
            model => model.Label,
            model => model.RowState.ToString()
        );

        foreach (
            var (value, outcome) in HelperParityPools.Around(
                "label",
                unconvertible: null,
                nonAsciiConverts: true
            )
        )
        {
            yield return Row("text", value, null, outcome, "label", text);
        }

        foreach (
            var edge in new[] { "str-surrogate", "str-like-wildcard", "str-quote", "str-non-ascii" }
        )
        {
            foreach (var sample in ValueEdgeSamples.For(edge))
            {
                yield return Row(
                    "text",
                    new PoolValue<string>(edge, (string)sample.Value.Value!, sample.Value.Why),
                    null,
                    HelperParityOutcome.Converted,
                    "label",
                    text
                );
            }
        }

        var intProbe = ProbeOf(
            (model, value) => model.BindingProbeId = value,
            (model, value) => model.WriteProbeIdByHelper(value),
            nameof(BlankProbeEditModel.BindingProbeId),
            model => model.ProbeId
        );
        var intValid = BindingInputPool.Formatted(
            IntegerPool.Named(7, int.MaxValue, IntegerPool.Integral)
        );

        foreach (
            var (value, outcome) in HelperParityPools.Around(intValid.Value, Unparsable, false)
        )
        {
            yield return Row("int", value, null, outcome, intValid.Value, intProbe);
        }

        foreach (
            var (value, outcome) in new (PoolValue<string>, HelperParityOutcome)[]
            {
                (
                    BindingInputPool.Formatted(
                        IntegerPool.Named(7, int.MaxValue, IntegerPool.BeyondColumnRange)
                    ),
                    HelperParityOutcome.Error
                ),
                (
                    BindingInputPool.Formatted(IntegerPool.TypeMinOf(int.MinValue)),
                    HelperParityOutcome.Converted
                ),
                (
                    BindingInputPool.Formatted(IntegerPool.BelowTypeMinOf(int.MinValue)),
                    HelperParityOutcome.Error
                ),
                (
                    Prefixed(
                        "dec",
                        BindingInputPool.Formatted(DecimalPool.Named(7m, 0, DecimalPool.Fraction))
                    ),
                    HelperParityOutcome.Error
                ),
            }
        )
        {
            yield return Row("int", value, null, outcome, intValid.Value, intProbe);
        }

        var boolProbe = ProbeOf(
            (model, value) => model.BindingFlag = value,
            (model, value) => model.WriteFlagByHelper(value),
            nameof(BlankProbeEditModel.BindingFlag),
            model => model.Flag
        );
        var boolValues = BooleanPool
            .Values.Select(value => new PoolValue<string>(
                value.Name,
                value.Value.ToString(CultureInfo.CurrentCulture),
                value.Why
            ))
            .ToArray();

        foreach (
            var (value, outcome) in HelperParityPools.Around(boolValues[0].Value, Unparsable, false)
        )
        {
            yield return Row("bool", value, null, outcome, boolValues[0].Value, boolProbe);
        }

        yield return Row(
            "bool",
            boolValues[1],
            null,
            HelperParityOutcome.Converted,
            boolValues[0].Value,
            boolProbe
        );

        var dateProbe = ProbeOf(
            (model, value) => model.BindingSeenAt = value,
            (model, value) => model.WriteSeenAtByHelper(value),
            nameof(BlankProbeEditModel.BindingSeenAt),
            model => model.SeenAt
        );
        var anchorDay = new DateTime(2026, 3, 14);
        var dateValues = DateTimePool
            .Around(anchorDay)
            .Select(BindingInputPool.Formatted)
            .ToArray();
        var dateValid = dateValues.Single(value => value.Name == DateTimePool.TimeOfDay).Value;

        foreach (var (value, outcome) in HelperParityPools.Around(dateValid, Unparsable, false))
        {
            yield return Row("datetime", value, null, outcome, dateValid, dateProbe);
        }

        foreach (var value in dateValues.Where(value => value.Name != DateTimePool.TimeOfDay))
        {
            yield return Row(
                "datetime",
                value,
                null,
                HelperParityOutcome.Converted,
                dateValid,
                dateProbe
            );
        }

        var decimalProbe = ProbeOf(
            (model, value) => model.BindingRate = value,
            (model, value) => model.WriteRateByHelper(value),
            nameof(BlankProbeEditModel.BindingRate),
            model => model.Rate
        );
        var decimalValues = DecimalPool
            .Around(7m, 2)
            .Append(DecimalPool.BeyondPrecisionOf(9, 2))
            .Append(DecimalPool.BeyondLong with { Name = "beyond-long" })
            .Select(BindingInputPool.Formatted)
            .ToArray();
        var decimalValid = decimalValues[0].Value;

        foreach (var (value, outcome) in HelperParityPools.Around(decimalValid, Unparsable, false))
        {
            yield return Row("decimal", value, null, outcome, decimalValid, decimalProbe);
        }

        foreach (var value in decimalValues.Skip(1))
        {
            yield return Row(
                "decimal",
                value,
                null,
                HelperParityOutcome.Converted,
                decimalValid,
                decimalProbe
            );
        }

        var binaryProbe = ProbeOf(
            (model, value) => model.BindingChunk = value,
            (model, value) => model.WriteChunkByHelper(value),
            nameof(BlankProbeEditModel.BindingChunk),
            model => model.Chunk
        );
        var binaryValid = BindingInputPool.Base64OfLength(8);

        foreach (
            var (value, outcome) in HelperParityPools.Around(binaryValid.Value, NotBase64, false)
        )
        {
            yield return Row("binary", value, null, outcome, binaryValid.Value, binaryProbe);
        }

        yield return Row(
            "binary",
            BindingInputPool.Base64OfLength(9),
            null,
            HelperParityOutcome.Converted,
            binaryValid.Value,
            binaryProbe
        );
    }

    /// <summary>どの型にも解析できない ASCII の入力</summary>
    private const string Unparsable = "abc";

    /// <summary>Base64 でない ASCII の入力</summary>
    private const string NotBase64 = "@@";

    /// <summary>行の札（この表の行はどれも setter の助けを確かめる）</summary>
    private static readonly RowTag HelperParityTag = RowTag.Reason(
        RowTagKind.NewFeature,
        "EditModel の setter の助け（SetTextInput・SetParsedInput・SetBinaryInput と値オブジェクトの 3 つ）を足した区切りの行"
    );

    private static ScenarioRow<EditModelHelperParityCase> Row(
        string conversion,
        PoolValue<string> input,
        ValueColumn? column,
        HelperParityOutcome outcome,
        string prior,
        HelperParityProbe probe
    ) =>
        new(
            $"helper-parity-{conversion}-{input.Name}",
            null,
            $"{conversion} の変換の setter の助けは生成の setter と同じ結果を作る（{input.Why}）",
            new(
                conversion,
                input,
                column,
                outcome,
                prior,
                probe.Create,
                probe.WriteGenerated,
                probe.WriteHelper,
                probe.BindingPropertyName,
                probe.Binding,
                probe.Confirmed,
                probe.State
            )
        )
        {
            Tag = HelperParityTag,
        };

    /// <summary>名前に出どころの前置きを付けたプールの値（表の中で名前を一意にする）</summary>
    private static PoolValue<string> Prefixed(string prefix, PoolValue<string> value) =>
        value with
        {
            Name = prefix + "-" + value.Name,
        };

    /// <summary>BlankProbeEditModel の列の探針</summary>
    private static HelperParityProbe ProbeOf(
        Action<BlankProbeEditModel, string> writeGenerated,
        Action<BlankProbeEditModel, string> writeHelper,
        string bindingPropertyName,
        Func<BlankProbeEditModel, object?> confirmed
    ) =>
        Probe(
            BuildLoadedModel,
            writeGenerated,
            writeHelper,
            bindingPropertyName,
            model =>
                (string)
                    typeof(BlankProbeEditModel).GetProperty(bindingPropertyName)!.GetValue(model)!,
            confirmed,
            model => model.RowState.ToString()
        );

    private static HelperParityProbe Probe<TModel>(
        Func<TModel> create,
        Action<TModel, string> writeGenerated,
        Action<TModel, string> writeHelper,
        string bindingPropertyName,
        Func<TModel, string> binding,
        Func<TModel, object?> confirmed,
        Func<TModel, string> state
    )
        where TModel : class =>
        new(
            () => create(),
            (model, value) => writeGenerated((TModel)model, value),
            (model, value) => writeHelper((TModel)model, value),
            bindingPropertyName,
            model => binding((TModel)model),
            model => confirmed((TModel)model),
            model => state((TModel)model)
        );
}

/// <summary>BlankProbeEditModel の setter の助けの探針（生成の列の入力のフィールドへ書く）</summary>
public sealed partial class BlankProbeEditModel
{
    /// <summary>ProbeId を SetParsedInput で書く</summary>
    internal void WriteProbeIdByHelper(string value) =>
        SetParsedInput<int>(ref _bindingProbeId, value, nameof(BindingProbeId));

    /// <summary>Flag を SetParsedInput で書く</summary>
    internal void WriteFlagByHelper(string value) =>
        SetParsedInput<bool>(ref _bindingFlag, value, nameof(BindingFlag));

    /// <summary>SeenAt を SetParsedInput で書く</summary>
    internal void WriteSeenAtByHelper(string value) =>
        SetParsedInput<DateTime>(ref _bindingSeenAt, value, nameof(BindingSeenAt));

    /// <summary>Rate を SetParsedInput で書く</summary>
    internal void WriteRateByHelper(string value) =>
        SetParsedInput<decimal>(ref _bindingRate, value, nameof(BindingRate));

    /// <summary>Chunk を SetBinaryInput で書く</summary>
    internal void WriteChunkByHelper(string value) =>
        SetBinaryInput(ref _bindingChunk, value, nameof(BindingChunk));
}

/// <summary>BlankCodeEditModel の setter の助けの探針</summary>
public sealed partial class BlankCodeEditModel
{
    /// <summary>Label を SetTextInput で書く</summary>
    internal void WriteLabelByHelper(string value) =>
        SetTextInput(ref _bindingLabel, value, nameof(BindingLabel));
}
