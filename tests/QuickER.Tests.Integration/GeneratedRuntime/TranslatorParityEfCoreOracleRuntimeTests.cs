using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Dialects;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// <see cref="TranslatorParityEfCoreRuntimeTestsBase"/> の述語の表を、方言切替で Oracle へ写した図から生成した EF Core 版
/// Repository で、実 Oracle（Testcontainers）へ流す派生
/// </summary>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(OracleContainerCollection.Name)]
[RuntimeCell(RuntimeFeatures.TranslatorParity, RuntimeTarget.EfCoreOracle)]
public sealed class TranslatorParityEfCoreOracleRuntimeTests(OracleContainerFixture fixture)
    : TranslatorParityEfCoreRuntimeTestsBase
{
    /// <summary>この派生の値の束縛の Theory が流す行（基底の <see cref="TranslatorParityEfCoreRuntimeTestsBase.Binding_MatchesCSharp"/> の出どころ）</summary>
    public static TheoryData<string> BindingIds() =>
        BindingIdsOf<TranslatorParityEfCoreOracleRuntimeTests>();

    /// <summary>EF Core（Oracle）の答えが C# と割れると分かっている行と、その理由</summary>
    /// <remarks>
    /// 整数の列と decimal の列の比較は、EF Core が整数の列を相手の列の型へ CAST し、その型に入らない行で桁あふれの例外になる
    /// （docs/code-generation.ja.md「大文字小文字・空白・日付部品」の既知の割り切り）。
    /// </remarks>
    private static readonly IReadOnlyDictionary<string, string> KnownRows = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal)
    {
        ["boxed-decimal-bigint-equals-boxed-value"] = ObjectReferenceEquality,
        ["boxed-decimal-bigint-not-equals-boxed-value"] = ObjectReferenceEquality,
        ["boxed-decimal-bigint-equals-method-boxed-value"] = BoxedReceiverEqualsObject,
        ["int-column-greater-decimal-column"] = ColumnCast,
        ["int-column-equals-decimal-column"] = ColumnCast,
        ["int-key-sign-cast-equals-decimal-sign-boundary"] = SignOnlyCastDecimalValue,
        ["ordering-cast-only-key"] = OrderingSignOnlyCast,
        ["ordering-ratio-with-nulls-include"] = NullsSortLast,
        ["ordering-ratio-with-nulls-include-descending"] = NullsSortLast,
        ["comparer-contravariant-object-comparer-contains"] = TranslatorFixGap,
        ["comparer-sorted-object-set-contains"] = TranslatorFixGap,
        [OrdinalColumnEqualsRowId] = TranslatorFixUntranslatable,
        [OrdinalContainsValueRowId] = TranslatorFixUntranslatable,
        [CurrentCultureColumnEqualsRowId] = TranslatorFixUntranslatable,
        [InvariantCultureColumnEqualsRowId] = TranslatorFixUntranslatable,
    };

    /// <inheritdoc />
    /// <remarks>
    /// 手書きの operator ! の行：EF Core の Oracle プロバイダが bool の定数を値オブジェクトの変換に通してリテラルを書こうとし、
    /// InvalidCastException で断る（理由は基底の CommonKnown の同じ行）。利用者の Equals(object) を持つ要素の行：ODP.NET が利用者の型の値を
    /// 範囲の外として断る
    /// </remarks>
    protected override IReadOnlyDictionary<string, Type> KnownParameterRefusals { get; } =
        new Dictionary<string, Type>(StringComparer.Ordinal)
        {
            [TranslatorParityPredicateRows.ValueObjectUserNotOperator] =
                typeof(InvalidCastException),
            [UserEqualsElementRowId] = typeof(ArgumentException),
        };

    /// <inheritdoc />
    /// <remarks>理由が <see cref="ColumnCast"/>（DB が ORA-01438 で断る）・<see cref="TranslatorFixUntranslatable"/>（EF Core が翻訳できずに断る）の行を、理由から機械的に選ぶ</remarks>
    protected override IReadOnlySet<string> KnownRefusalsOnly { get; } =
        KnownRows
            .Where(pair => pair.Value is ColumnCast or TranslatorFixUntranslatable)
            .Select(pair => pair.Key)
            .ToHashSet(StringComparer.Ordinal);

    private const string NullsSortLast =
        "Oracle は null を最大の値とみなし、昇順で末尾・降順で先頭に並べる。EF Core はつないだ DB の並べ方に従い、C# の OrderBy は null を最小に置く（docs/code-generation.md「Known divergences from a real database」：Ordering treats null as the smallest value）";

    private const string ColumnCast =
        "整数の列と decimal の列の比較は、EF Core が整数の列を相手の列の型（DECIMAL(10,2)）へ CAST し、整数部の桁が入らない行で ORA-01438 になる（docs/code-generation.ja.md「大文字小文字・空白・日付部品」の既知の割り切り）";

    /// <summary>生成物に列が無いので流せない行と、その理由</summary>
    private static readonly IReadOnlyDictionary<string, string> NotApplicableRows = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal)
    {
        ["time-scaled-equals-finer"] = NoTimeSpanType,
        ["time-scaled-less-finer"] = NoTimeSpanType,
        ["comparer-default-clock-comparer-contains"] = NoTimeSpanType,
        ["time-out-of-day-equals"] = NoTimeSpanType,
        ["time-out-of-day-equals-method"] = NoTimeSpanType,
        ["time-out-of-day-boxed-receiver-equals-method"] = NoTimeSpanType,
        ["time-out-of-day-not-equals-negative"] = NoTimeSpanType,
        ["time-out-of-day-less"] = NoTimeSpanType,
        ["time-out-of-day-greater"] = NoTimeSpanType,
        ["time-out-of-day-greater-or-equal-negative"] = NoTimeSpanType,
        ["time-out-of-day-less-or-equal-negative"] = NoTimeSpanType,
        ["time-out-of-day-value-on-left"] = NoTimeSpanType,
        ["time-out-of-day-negated-equals"] = NoTimeSpanType,
        ["time-out-of-day-in-mixed"] = NoTimeSpanType,
        ["time-out-of-day-not-in-only"] = NoTimeSpanType,
    };

    private const string NoTimeSpanType =
        "Oracle の型マッパーに TimeSpan に写す型が無く、方言切替が time(2) の列 clock を写せない（図から外す）";

    private static TranslatorParityEfCoreGenerated.Generated Generated =>
        TranslatorParityEfCoreGenerated.For(DialectNames.Oracle);

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string> Known => KnownRows;

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string> NotApplicable => NotApplicableRows;

    /// <inheritdoc />
    protected override TranslatorParityEfCoreBinding Binding => Generated.Binding;

    /// <inheritdoc />
    protected override TranslatorParityEfCoreBinding ValueObjectBinding => Generated.ValueObjects;

    /// <inheritdoc />
    protected override async Task<ServiceProvider> CreateProviderAsync()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);
        await fixture.ExecuteAsync(Generated.Ddl, Ct);

        return Binding.CreateProvider(options =>
            options
                .UseOracle(fixture.ConnectionString)
                .IgnoreServiceProviderCacheLimit()
                .AddInterceptors(BindingParameterCapture.EfCoreInterceptor)
        );
    }

    /// <inheritdoc />
    protected override ServiceProvider CreateValueObjectProvider() =>
        ValueObjectBinding.CreateProvider(options =>
            options
                .UseOracle(fixture.ConnectionString)
                .IgnoreServiceProviderCacheLimit()
                .AddInterceptors(BindingParameterCapture.EfCoreInterceptor)
        );
}
