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
/// <see cref="TranslatorParityEfCoreRuntimeTestsBase"/> の述語の表を、方言切替で PostgreSQL へ写した図から生成した EF Core 版
/// Repository で、実 PostgreSQL（Testcontainers）へ流す派生
/// </summary>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(PostgreSqlContainerCollection.Name)]
[RuntimeCell(RuntimeFeatures.TranslatorParity, RuntimeTarget.EfCorePostgreSql)]
public sealed class TranslatorParityEfCorePostgreSqlRuntimeTests(PostgreSqlContainerFixture fixture)
    : TranslatorParityEfCoreRuntimeTestsBase
{
    /// <summary>この派生の値の束縛の Theory が流す行（基底の <see cref="TranslatorParityEfCoreRuntimeTestsBase.Binding_MatchesCSharp"/> の出どころ）</summary>
    public static TheoryData<string> BindingIds() =>
        BindingIdsOf<TranslatorParityEfCorePostgreSqlRuntimeTests>();

    /// <summary>EF Core（PostgreSQL）の答えが C# と割れると分かっている行と、その理由</summary>
    /// <remarks>
    /// どれも docs/code-generation-queries.ja.md「大文字小文字・空白・日付部品」に書いた割り切り。PostgreSQL の <c>timestamp</c>・<c>time</c> は
    /// マイクロ秒までしか持たず、Npgsql はそれより細かい値をマイクロ秒へ切り詰めて送る。整数の列と decimal の列の比較は、EF Core が
    /// 整数の列を相手の列の型へ CAST し、その型に入らない行で桁あふれの例外になる。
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
        ["int-column-greater-decimal-column"] = ColumnCast,
        ["int-column-equals-decimal-column"] = ColumnCast,
        ["offset-greater-or-equal-instant"] = NonUtcOffset,
        ["offset-negated-equals"] = NonUtcOffset,
        ["offset-in-mixed-offsets"] = NonUtcOffset,
        ["comparer-default-offset-comparer-contains"] = NonUtcOffset,
        ["int-key-sign-cast-equals-decimal-sign-boundary"] = SignOnlyCastDecimalValue,
        ["ordering-cast-only-key"] = OrderingSignOnlyCast,
        ["ordering-ratio-with-nulls-include"] = NullsSortLast,
        ["ordering-ratio-with-nulls-include-descending"] = NullsSortLast,
        ["comparer-contravariant-object-comparer-contains"] = TranslatorFixGap,
        ["comparer-sorted-object-set-contains"] = TranslatorFixGap,
        ["column-datetime-to-offset-greater-or-equal"] = TranslatorFixColumnOffsetConversion,
        [OrdinalColumnEqualsRowId] = TranslatorFixUntranslatable,
        [OrdinalContainsValueRowId] = TranslatorFixUntranslatable,
        ["nullable-decimal-columns-negated-greater"] = NumericMoneyColumns,
        ["decimal-column-ulong-value-equals-max"] = MoneyOutOfRange,
        ["decimal-column-ulong-value-not-equals-max"] = MoneyOutOfRange,
        ["decimal-column-ulong-value-less-sign-boundary"] = MoneyOutOfRange,
    };

    private const string MoneyOutOfRange =
        "money の列と比べる値は money で送られ、値が money の範囲（±92,233,720,368,547,758.07）の外なら、Npgsql が束縛の時点で OverflowException を投げる（違う行は返さない。docs/code-generation-queries.ja.md「大文字小文字・空白・日付部品」の money の既知の割り切り）";

    private const string NumericMoneyColumns =
        "decimal の列（numeric(10,2)）と money の列の比較は、PostgreSQL に numeric と money の比較の演算子が無いので、否定の有無に依らず operator does not exist（42883）で断る（docs/code-generation-queries.ja.md「大文字小文字・空白・日付部品」の money の既知の割り切り）";

    private const string NullsSortLast =
        "PostgreSQL は null を最大の値とみなし、昇順で末尾・降順で先頭に並べる。EF Core はつないだ DB の並べ方に従い、C# の OrderBy は null を最小に置く（docs/code-generation-backends.md「Known divergences from a real database」：Ordering treats null as the smallest value）";

    private const string NonUtcOffset =
        "PostgreSQL の timestamptz は時差 0（UTC）の値だけを扱い、Npgsql が時差 0 でない DateTimeOffset のパラメータを ArgumentException で断る（docs/code-generation-queries.ja.md「大文字小文字・空白・日付部品」の DateTimeOffset の既知の割り切り）";

    /// <inheritdoc />
    /// <remarks>
    /// 時差 0 でない DateTimeOffset と比べる行（Npgsql が timestamptz へ送れないとして断る）と、利用者の Equals(object) を持つ要素の行
    /// （Npgsql が利用者の型を integer として書けないとして断る）と、money の列と money の範囲の外の値を比べる行（Npgsql の束縛が
    /// OverflowException を投げる）。
    /// </remarks>
    protected override IReadOnlyDictionary<string, Type> KnownParameterRefusals { get; } =
        new Dictionary<string, Type>(
            KnownRows
                .Where(pair => pair.Value == NonUtcOffset)
                .ToDictionary(
                    pair => pair.Key,
                    _ => typeof(ArgumentException),
                    StringComparer.Ordinal
                ),
            StringComparer.Ordinal
        )
        {
            [UserEqualsElementRowId] = typeof(NotSupportedException),
            ["decimal-column-ulong-value-equals-max"] = typeof(OverflowException),
            ["decimal-column-ulong-value-not-equals-max"] = typeof(OverflowException),
            ["decimal-column-ulong-value-less-sign-boundary"] = typeof(OverflowException),
        };

    /// <inheritdoc />
    /// <remarks>理由が <see cref="NonUtcOffset"/>（Npgsql が断る）・<see cref="ColumnCast"/>（DB が桁あふれで断る）・<see cref="TranslatorFixUntranslatable"/>（EF Core が翻訳できずに断る）・<see cref="MoneyOutOfRange"/>（Npgsql の束縛が断る）の行を、理由から機械的に選ぶ。</remarks>
    protected override IReadOnlySet<string> KnownRefusalsOnly { get; } =
        KnownRows
            .Where(pair =>
                pair.Value
                    is NonUtcOffset
                        or ColumnCast
                        or TranslatorFixUntranslatable
                        or MoneyOutOfRange
            )
            .Select(pair => pair.Key)
            .ToHashSet(StringComparer.Ordinal);

    private const string SubMicrosecond =
        "PostgreSQL の timestamp・time はマイクロ秒までしか持たず、Npgsql が 1 マイクロ秒より細かい値を切り詰めて比べる（docs/code-generation-queries.ja.md「大文字小文字・空白・日付部品」の既知の割り切り）";

    private const string ColumnCast =
        "整数の列と decimal の列の比較は、EF Core が整数の列を相手の列の型（numeric(10,2)）へ CAST し、整数部の桁が入らない行で桁あふれの例外になる（docs/code-generation-queries.ja.md「大文字小文字・空白・日付部品」の既知の割り切り）";

    private static TranslatorParityEfCoreGenerated.Generated Generated =>
        TranslatorParityEfCoreGenerated.For(DialectNames.PostgreSql);

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string> Known => KnownRows;

    /// <inheritdoc />
    protected override bool RewritesUserRange => true;

    /// <inheritdoc />
    protected override TranslatorParityEfCoreBinding Binding => Generated.Binding;

    /// <inheritdoc />
    protected override TranslatorParityEfCoreBinding ValueObjectBinding => Generated.ValueObjects;

    /// <summary>
    /// Npgsql は <c>timestamp with time zone</c> の列へ UTC 以外のオフセットの DateTimeOffset を書けない（docs のコード生成の
    /// 「EF Core に教える列の型」の Npgsql の規則）ので、シードのオフセットつき日時を UTC へ直す
    /// </summary>
    protected override object? SeedValue(PropertyInfo target, object? value) =>
        value is DateTimeOffset offset ? offset.ToUniversalTime() : value;

    /// <inheritdoc />
    protected override async Task<ServiceProvider> CreateProviderAsync()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);
        await fixture.ExecuteAsync(Generated.Ddl, Ct);

        return Binding.CreateProvider(options =>
            options
                .UseNpgsql(fixture.ConnectionString)
                .IgnoreServiceProviderCacheLimit()
                .AddInterceptors(BindingParameterCapture.EfCoreInterceptor)
        );
    }

    /// <inheritdoc />
    protected override ServiceProvider CreateValueObjectProvider() =>
        ValueObjectBinding.CreateProvider(options =>
            options
                .UseNpgsql(fixture.ConnectionString)
                .IgnoreServiceProviderCacheLimit()
                .AddInterceptors(BindingParameterCapture.EfCoreInterceptor)
        );
}
