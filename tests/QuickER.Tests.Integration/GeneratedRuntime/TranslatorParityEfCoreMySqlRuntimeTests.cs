using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Dialects;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// <see cref="TranslatorParityEfCoreRuntimeTestsBase"/> の述語の表を、方言切替で MySQL へ写した図から生成した EF Core 版
/// Repository で、実 MySQL（Testcontainers）へ流す派生
/// </summary>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(MySqlContainerCollection.Name)]
[RuntimeCell(RuntimeFeatures.TranslatorParity, RuntimeTarget.EfCoreMySql)]
public sealed class TranslatorParityEfCoreMySqlRuntimeTests(MySqlContainerFixture fixture)
    : TranslatorParityEfCoreRuntimeTestsBase
{
    /// <summary>EF Core（MySQL）の答えが C# と割れると分かっている行と、その理由</summary>
    /// <remarks>
    /// MySQL の <c>datetime</c>・<c>time</c> はマイクロ秒までしか持たず、ドライバはそれより細かい値をマイクロ秒へ切り詰めて送る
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
        ["datetime2-scaled-equals-finer"] = SubMicrosecond,
        ["datetime2-scaled-less-finer"] = SubMicrosecond,
        ["time-scaled-equals-finer"] = SubMicrosecond,
        ["time-scaled-less-finer"] = SubMicrosecond,
        ["int-key-sign-cast-equals-decimal-sign-boundary"] = SignOnlyCastDecimalValue,
        ["bigint-column-double-of-float-equals"] = TranslatorFixFloatColumnCast,
        ["wide-column-double-of-float-equals"] = TranslatorFixFloatColumnCast,
        ["wide-column-float-equals"] = TranslatorFixFloatColumnCast,
        ["column-datetime-to-offset-greater-or-equal"] = TranslatorFixColumnOffsetConversion,
    };

    private const string SubMicrosecond =
        "MySQL の datetime・time はマイクロ秒までしか持たず、ドライバが 1 マイクロ秒より細かい値を切り詰めて比べる（docs/code-generation.ja.md「大文字小文字・空白・日付部品」の既知の割り切り）";

    /// <summary>生成物の列の型が違うので流せない行と、その理由</summary>
    private static readonly IReadOnlyDictionary<string, string> NotApplicableRows = new[]
    {
        "offset-equals-same-instant-other-offset",
        "offset-not-equals-same-instant-other-offset",
        "offset-less-instant-order-differs-from-local",
        "offset-greater-or-equal-instant",
        "offset-value-on-left",
        "offset-negated-equals",
        "offset-in-mixed-offsets",
        "offset-not-in-with-null",
        "comparer-default-offset-comparer-contains",
    }.ToDictionary(id => id, _ => NoDateTimeOffsetType, StringComparer.Ordinal);

    private const string NoDateTimeOffsetType =
        "MySQL の型マッパーに DateTimeOffset に写す型が無く、方言切替が datetimeoffset の列 at_offset を timestamp（DateTime）へ写すので、DateTimeOffset の値と比べる述語を付け替えられない";

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string> NotApplicable => NotApplicableRows;

    private static TranslatorParityEfCoreGenerated.Generated Generated =>
        TranslatorParityEfCoreGenerated.For(DialectNames.MySql);

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string> Known => KnownRows;

    /// <inheritdoc />
    /// <remarks>利用者の Equals(object) を持つ要素の行（MySqlConnector が利用者の型を <see cref="IConvertible"/> でないとして断る）</remarks>
    protected override IReadOnlyDictionary<string, Type> KnownParameterRefusals { get; } =
        new Dictionary<string, Type>(StringComparer.Ordinal)
        {
            [UserEqualsElementRowId] = typeof(InvalidCastException),
        };

    /// <inheritdoc />
    protected override TranslatorParityEfCoreBinding Binding => Generated.Binding;

    /// <summary>
    /// MySQL はオフセットつき日時の型を持たず、方言切替が <c>at_offset</c> を <c>timestamp</c>（DateTime）へ写すので、
    /// シードのオフセットつき日時はその日時の部分を入れる（この列を参照する行は <see cref="NotApplicable"/> で流さない）
    /// </summary>
    protected override object? SeedValue(PropertyInfo target, object? value) =>
        value is DateTimeOffset offset && target.PropertyType != typeof(DateTimeOffset?)
            ? offset.DateTime
            : value;

    /// <inheritdoc />
    protected override async Task<ServiceProvider> CreateProviderAsync()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        // 行ごとに同じ DDL なので、前の行の表が残っていれば行を消すだけで済ませる（MySQL の表の作り直しは 1 行の時間の多くを占める）
        await fixture.ResetToDdlAsync(Generated.Ddl, Ct);

        return Binding.CreateProvider(options =>
            options
                .UseMySQL(fixture.ConnectionString)
                .IgnoreServiceProviderCacheLimit()
                .AddInterceptors(BindingParameterCapture.EfCoreInterceptor)
        );
    }
}
