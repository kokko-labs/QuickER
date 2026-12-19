using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using QuickER.Tests.GeneratedFixture;
using QuickER.Tests.TestSupport.Engines;
using QuickER.Tests.TestSupport.ValuePools;

namespace QuickER.Tests.GeneratedBinaryVoFixture;

/// <summary>
/// em-helper-parity（値オブジェクトの 3 つの変換）：setter の助け（<c>SetValueObjectInput</c>・<c>SetParsedValueObjectInput</c>・
/// <c>SetBinaryValueObjectInput</c>）が、同じ列の生成の setter と同じ確定値・入力・エラー・通知を作る
/// </summary>
/// <remarks>
/// 助けは <see cref="ViewProbeEditModel"/> の生成の列の入力のフィールドとバインディングのプロパティ名で呼ぶ（下の partial）。
/// 値オブジェクトが断る腕は、<c>title</c> の長さ（nvarchar(40)）・<c>rate</c> の精度とスケール（decimal(9,2)）・
/// <c>stamp</c> の長さ（varbinary(16)。生成の値オブジェクトはバイト列の長さを見ないので、下の <see cref="StampValue"/> の OnValidate が断る）で通す。
/// </remarks>
internal static partial class EditModelScenarioRows
{
    /// <summary>em-helper-parity：値オブジェクトの 3 つの変換の助けと生成の setter の一致</summary>
    internal static ScenarioTable<EditModelHelperParityCase> HelperParities =>
        new(EngineIds.GeneratedRuntime, HelperParityRows());

    /// <summary>行の入力（値のプールの観測にも使う）</summary>
    internal static IEnumerable<EditModelHelperParityCase> HelperParityInputs() =>
        HelperParityRows().Select(row => row.Input);

    /// <summary>title の列の相（長さ 40）</summary>
    private static ValueColumn TitleColumn => ValueColumn.FromSqlType("nvarchar(40)");

    /// <summary>Base64 でない ASCII の入力</summary>
    private const string NotBase64 = "@@";

    /// <summary>行の札（この表の行はどれも setter の助けを確かめる）</summary>
    private static readonly RowTag HelperParityTag = RowTag.Reason(
        RowTagKind.NewFeature,
        "EditModel の setter の助け（SetValueObjectInput・SetParsedValueObjectInput・SetBinaryValueObjectInput と値オブジェクトでない 3 つ）を足した区切りの行"
    );

    private static IEnumerable<ScenarioRow<EditModelHelperParityCase>> HelperParityRows()
    {
        var title = Probe(
            (model, value) => model.BindingTitle = value,
            (model, value) => model.WriteTitleByHelper(value),
            nameof(ViewProbeEditModel.BindingTitle),
            model => model.BindingTitle,
            model => model.Title
        );
        var titleValues = TextPool.Around("title", 40);

        foreach (
            var (value, outcome) in HelperParityPools.Around(
                "title",
                unconvertible: null,
                nonAsciiConverts: true
            )
        )
        {
            yield return HelperRow("vo-text", value, TitleColumn, outcome, "title", title);
        }

        foreach (var value in titleValues.Where(value => value.Name != TextPool.NonAscii))
        {
            yield return HelperRow(
                "vo-text",
                value,
                TitleColumn,
                value.Name == TextPool.BeyondLength
                    ? HelperParityOutcome.Error
                    : HelperParityOutcome.Converted,
                "title",
                title
            );
        }

        var rate = Probe(
            (model, value) => model.BindingRate = value,
            (model, value) => model.WriteRateByHelper(value),
            nameof(ViewProbeEditModel.BindingRate),
            model => model.BindingRate,
            model => model.Rate
        );
        var rateValues = DecimalPool
            .Around(7m, 2)
            .Append(DecimalPool.BeyondPrecisionOf(9, 2))
            .Append(DecimalPool.BeyondLong with { Name = "beyond-long" })
            .ToArray();
        var rateValid = BindingInputPool.Formatted(rateValues[0]).Value;

        foreach (var (value, outcome) in HelperParityPools.Around(rateValid, Unparsable, false))
        {
            yield return HelperRow("vo-decimal", value, null, outcome, rateValid, rate);
        }

        foreach (var value in rateValues.Skip(1))
        {
            yield return HelperRow(
                "vo-decimal",
                BindingInputPool.Formatted(value),
                null,
                RateValue.Validate(value.Value, new List<string>())
                    ? HelperParityOutcome.Converted
                    : HelperParityOutcome.Error,
                rateValid,
                rate
            );
        }

        var probeId = Probe(
            (model, value) => model.BindingProbeId = value,
            (model, value) => model.WriteProbeIdByHelper(value),
            nameof(ViewProbeEditModel.BindingProbeId),
            model => model.BindingProbeId,
            model => model.ProbeId
        );
        var idValid = BindingInputPool.Formatted(
            IntegerPool.Named(7, int.MaxValue, IntegerPool.Integral)
        );

        foreach (var (value, outcome) in HelperParityPools.Around(idValid.Value, Unparsable, false))
        {
            yield return HelperRow("vo-int", value, null, outcome, idValid.Value, probeId);
        }

        yield return HelperRow(
            "vo-int",
            BindingInputPool.Formatted(
                IntegerPool.Named(7, int.MaxValue, IntegerPool.BeyondColumnRange)
            ),
            null,
            HelperParityOutcome.Error,
            idValid.Value,
            probeId
        );

        var stamp = Probe(
            (model, value) => model.BindingStamp = value,
            (model, value) => model.WriteStampByHelper(value),
            nameof(ViewProbeEditModel.BindingStamp),
            model => model.BindingStamp,
            model => model.Stamp
        );
        var stampValid = BindingInputPool.Base64OfLength(StampValue.MaxLength);

        foreach (
            var (value, outcome) in HelperParityPools.Around(stampValid.Value, NotBase64, false)
        )
        {
            yield return HelperRow("vo-binary", value, null, outcome, stampValid.Value, stamp);
        }

        yield return HelperRow(
            "vo-binary",
            BindingInputPool.Base64OfLength(StampValue.MaxLength + 1),
            null,
            HelperParityOutcome.Error,
            stampValid.Value,
            stamp
        );
    }

    private static ScenarioRow<EditModelHelperParityCase> HelperRow(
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

    private static HelperParityProbe Probe(
        Action<ViewProbeEditModel, string> writeGenerated,
        Action<ViewProbeEditModel, string> writeHelper,
        string bindingPropertyName,
        Func<ViewProbeEditModel, string> binding,
        Func<ViewProbeEditModel, object?> confirmed
    ) =>
        new(
            () => Load(1, "loaded"),
            (model, value) => writeGenerated((ViewProbeEditModel)model, value),
            (model, value) => writeHelper((ViewProbeEditModel)model, value),
            bindingPropertyName,
            model => binding((ViewProbeEditModel)model),
            model => confirmed((ViewProbeEditModel)model),
            model => ((ViewProbeEditModel)model).RowState.ToString()
        );
}

/// <summary>ViewProbeEditModel の setter の助けの探針（生成の列の入力のフィールドへ書く）</summary>
public sealed partial class ViewProbeEditModel
{
    /// <summary>Title を SetValueObjectInput で書く</summary>
    internal void WriteTitleByHelper(string value) =>
        SetValueObjectInput<TitleValue>(ref _bindingTitle, value, nameof(BindingTitle));

    /// <summary>Rate を SetParsedValueObjectInput で書く</summary>
    internal void WriteRateByHelper(string value) =>
        SetParsedValueObjectInput<RateValue, decimal>(ref _bindingRate, value, nameof(BindingRate));

    /// <summary>ProbeId を SetParsedValueObjectInput で書く</summary>
    internal void WriteProbeIdByHelper(string value) =>
        SetParsedValueObjectInput<ProbeIdValue, int>(
            ref _bindingProbeId,
            value,
            nameof(BindingProbeId)
        );

    /// <summary>Stamp を SetBinaryValueObjectInput で書く</summary>
    internal void WriteStampByHelper(string value) =>
        SetBinaryValueObjectInput<StampValue>(ref _bindingStamp, value, nameof(BindingStamp));

    /// <summary>探針：Quantity の入力のフィールドへ、型を決めた SetParsedInput で書く（解析できない入力の文言の型名を見る）</summary>
    internal void WriteQuantityAs<TValue>(string value)
        where TValue : struct, IParsable<TValue> =>
        SetParsedInput<TValue>(ref _bindingQuantity, value, nameof(BindingQuantity));

    /// <summary>探針：列の表に無いバインディングのプロパティ名で Quantity の入力のフィールドへ書く</summary>
    internal void WriteQuantityUnderUnknownName(string value) =>
        SetParsedInput<int>(ref _bindingQuantity, value, "BindingMissing");
}

/// <summary>stamp の列の長さ（varbinary(16)）を断る値オブジェクトの検証（生成の値オブジェクトはバイト列の長さを見ない）</summary>
public sealed partial class StampValue
{
    /// <summary>列の長さ</summary>
    internal const int MaxLength = 16;

    static partial void OnValidate(byte[] value, ref List<string>? errors)
    {
        if (value.Length > MaxLength)
        {
            (errors ??= []).Add(
                string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} must be at most {1} bytes.",
                    DisplayName,
                    MaxLength
                )
            );
        }
    }
}
