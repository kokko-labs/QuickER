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
    /// <summary>この派生の値の束縛の Theory が流す行（基底の <see cref="TranslatorParityEfCoreRuntimeTestsBase.Binding_MatchesCSharp"/> の出どころ）</summary>
    public static TheoryData<string> BindingIds() =>
        BindingIdsOf<TranslatorParityEfCoreMySqlRuntimeTests>();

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
        // 手書きの序数の operator < を、EF Core は列の照合順序（MySQL の既定の大文字小文字を区別しない照合順序）の < で比べる
        [TranslatorParityPredicateRows.ValueObjectUserLessOperator] =
            ValueObjectHandWrittenOperator,
        ["boxed-decimal-bigint-equals-boxed-value"] = ObjectReferenceEquality,
        ["boxed-decimal-bigint-not-equals-boxed-value"] = ObjectReferenceEquality,
        ["boxed-decimal-bigint-equals-method-boxed-value"] = BoxedReceiverEqualsObject,
        ["datetime2-scaled-equals-finer"] = SubMicrosecond,
        ["datetime2-scaled-less-finer"] = SubMicrosecond,
        ["time-scaled-equals-finer"] = SubMicrosecond,
        ["time-scaled-less-finer"] = SubMicrosecond,
        ["int-key-sign-cast-equals-decimal-sign-boundary"] = SignOnlyCastDecimalValue,
        ["ordering-cast-only-key"] = OrderingSignOnlyCast,
        ["ordering-truncating-cast-then-id"] = OrderingValueChangingCast,
        ["bigint-column-double-of-float-equals"] = TranslatorFixFloatColumnCast,
        ["wide-column-double-of-float-equals"] = TranslatorFixFloatColumnCast,
        ["wide-column-float-equals"] = TranslatorFixFloatColumnCast,
        ["column-datetime-to-offset-greater-or-equal"] = TranslatorFixColumnOffsetConversion,
        [CurrentCultureColumnEqualsRowId] = CultureColumnEqualsTranslated,
        [InvariantCultureColumnEqualsRowId] = CultureColumnEqualsTranslated,
    };

    /// <summary>MySQL の EF Core 版が列どうしのカルチャの string.Equals を断らずに C# と違う行を返す指摘の名前</summary>
    private const string CultureColumnEqualsFinding = "efcore-mysql-culture-column-equals";

    /// <summary>列どうしのカルチャの string.Equals の割れの理由（直すまでの Pending）</summary>
    /// <remarks>
    /// <para>
    /// 直したら（断るか C# と同じ行を返すようになったら）、断るならこの理由を <see cref="TranslatorFixUntranslatable"/> へ戻して
    /// <see cref="KnownRefusalsOnly"/> で断ることを確かめ、同じ行を返すなら宣言を消す。
    /// </para>
    /// </remarks>
    private const string CultureColumnEqualsTranslated =
        "MySQL の EF Core 版は、列どうしの string.Equals に CurrentCulture・InvariantCulture を渡した式を断らずに翻訳し、C# と違う行を返す"
        + "（測った答え：MySQL は [11]・C# は [11, 140, 141, 142]。C# のカルチャの比べ方はソフトハイフンを無視し〔140 のソフトハイフンを挟んだ Alice と Alice〕、"
        + "合成済みの é と分解した é を同じとみなす〔141・142〕が、MySQL はどちらも別の値とし、大文字だけ違う 143 の ALICE と alice も返さない。"
        + "仕組み：プロバイダはカルチャの比べ方も序数と同じく相手の側に COLLATE utf8mb4_bin を付けて訳す〔値・関数と比べる行が断る例外の文 "
        + "Expression '… COLLATE utf8mb4_bin' in the SQL tree does not have a type mapping で確かめた〕。列どうしではその式に型の対応があるので訳せて、"
        + "二進の照合順序で比べる〔列どうしの SQL そのものは確かめていない〕）。"
        + "QuickER 版の翻訳器はこの形を名指しで断る。指摘 "
        + CultureColumnEqualsFinding
        + "・Pending・直すのは区切り F-a2（EF Core・生 SQL・翻訳器・リモートのサーバー）";

    /// <inheritdoc />
    /// <remarks>
    /// 理由が <see cref="TranslatorFixUntranslatable"/>（EF Core が翻訳できずに断る）の行を、理由から機械的に選ぶ（ほかの 4 方言と同じ選び方。
    /// 今の <see cref="Known"/> にこの理由の行は無い）
    /// </remarks>
    protected override IReadOnlySet<string> KnownRefusalsOnly { get; } =
        KnownRows
            .Where(pair => pair.Value is TranslatorFixUntranslatable)
            .Select(pair => pair.Key)
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>並びのキーの列の側の値を変える変換の割り切りの理由</summary>
    private const string OrderingValueChangingCast =
        "EF Core の MySQL のプロバイダは並びのキーの列の側の値を変える変換（(int) の切り捨て）を SQL に書かず、変換の前の式で並べるので、C# の変換で同じキーになり ThenBy で並ぶ行の順が割れる（指摘 "
        + TranslatorParityBindingKnownFailures.EfCoreNarrowingColumnCastFinding
        + "・Pending・きっかけ待ち。docs/code-generation.md「Letter case, whitespace, and date parts」の EF Core 版の Known limitation に、列は変換せずに値の側を変換する回避を書いた）";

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
    /// <remarks>コンテナの既定の照合順序は大文字小文字を無視する</remarks>
    protected override bool ComparesTextIgnoringCase => true;

    /// <inheritdoc />
    /// <remarks>利用者の Equals(object) を持つ要素の行（MySqlConnector が利用者の型を <see cref="IConvertible"/> でないとして断る）</remarks>
    protected override IReadOnlyDictionary<string, Type> KnownParameterRefusals { get; } =
        new Dictionary<string, Type>(StringComparer.Ordinal)
        {
            [UserEqualsElementRowId] = typeof(InvalidCastException),
        };

    /// <inheritdoc />
    protected override TranslatorParityEfCoreBinding Binding => Generated.Binding;

    /// <inheritdoc />
    protected override TranslatorParityEfCoreBinding ValueObjectBinding => Generated.ValueObjects;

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

    /// <inheritdoc />
    protected override ServiceProvider CreateValueObjectProvider() =>
        ValueObjectBinding.CreateProvider(options =>
            options
                .UseMySQL(fixture.ConnectionString)
                .IgnoreServiceProviderCacheLimit()
                .AddInterceptors(BindingParameterCapture.EfCoreInterceptor)
        );
}
