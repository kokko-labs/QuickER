using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedTranslatorParityEfCoreFixture;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// <see cref="TranslatorParityEfCoreRuntimeTestsBase"/> の述語の表を、実 SQL Server（Testcontainers）の EF Core 版 Repository へ流す派生
/// </summary>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(SqlServerContainerCollection.Name)]
[RuntimeCell(RuntimeFeatures.TranslatorParity, RuntimeTarget.EfCoreSqlServer)]
public sealed class TranslatorParityEfCoreSqlServerRuntimeTests(SqlServerContainerFixture fixture)
    : TranslatorParityEfCoreRuntimeTestsBase
{
    /// <summary>この派生の値の束縛の Theory が流す行（基底の <see cref="TranslatorParityEfCoreRuntimeTestsBase.Binding_MatchesCSharp"/> の出どころ）</summary>
    public static TheoryData<string> BindingIds() =>
        BindingIdsOf<TranslatorParityEfCoreSqlServerRuntimeTests>();

    /// <summary>EF Core（SQL Server）の答えが C# と割れると分かっている行と、その理由</summary>
    /// <remarks>
    /// Unicode でない列と ASCII の外の文字の定数の比較は、EF Core が定数を列の型の非 Unicode のリテラル（<c>N</c> の無い
    /// <c>'日本'</c>）として SQL へ書き込み、文字が <c>'??'</c> に化けて化けた行に一致する。パラメータでないので
    /// <c>SqlServerQueryParameterInterceptor</c> では直せない（docs/code-generation-queries.ja.md「大文字小文字・空白・日付部品」の既知の割り切り。簡易 DSL の条件は
    /// 文字列のリテラルを変数にして生成するので、この割り切りに当たらない）。
    /// 整数の列と decimal の列の比較は、EF Core が整数の列を相手の列の型へ CAST し、その型の整数部に入らない行で
    /// 桁あふれの例外になる（docs/code-generation-queries.ja.md「大文字小文字・空白・日付部品」の既知の割り切り。既定の decimal の型を広げても、列どうしの CAST は相手の列の型を取るので直らない）。
    /// </remarks>
    private static readonly IReadOnlyDictionary<string, string> KnownRows = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal)
    {
        // 手書きの序数の operator < を、EF Core は列の照合順序（大文字小文字を区別しない既定の照合順序）の < で比べる
        [TranslatorParityPredicateRows.ValueObjectUserLessOperator] =
            ValueObjectHandWrittenOperator,
        ["boxed-decimal-bigint-equals-boxed-value"] = ObjectReferenceEquality,
        ["boxed-decimal-bigint-not-equals-boxed-value"] = ObjectReferenceEquality,
        ["boxed-decimal-bigint-equals-method-boxed-value"] = BoxedReceiverEqualsObject,
        ["varchar-equals-non-ascii"] =
            "手書きの LINQ の定数は非 Unicode のリテラルになり、ASCII の外の文字が化ける（docs/code-generation-queries.ja.md「大文字小文字・空白・日付部品」の既知の割り切り）",
        ["varchar-not-equals-non-ascii"] =
            "手書きの LINQ の定数は非 Unicode のリテラルになり、ASCII の外の文字が化ける（docs/code-generation-queries.ja.md「大文字小文字・空白・日付部品」の既知の割り切り）",
        ["int-column-greater-decimal-column"] = ColumnCast,
        ["int-column-equals-decimal-column"] = ColumnCast,
        ["binary-equals-value"] = BinaryPadding,
        ["binary-not-equals-value"] = BinaryPadding,
        ["binary-equals-trailing-zero-value"] = BinaryPadding,
        ["binary-in-list"] = BinaryPadding,
        ["binary-not-in-list"] = BinaryPadding,
        ["binary-in-list-with-null"] = BinaryPadding,
        ["binary-column-equals-column"] = BinaryPadding,
        ["binary-column-not-equals-column"] = BinaryPadding,
        ["binary-equals-zero-excess-value"] = BinaryPadding,
        ["binary-not-equals-zero-excess-value"] = BinaryPadding,
        ["binary-in-zero-excess-values"] = BinaryPadding,
        ["binary-in-array-zero-excess-values"] = BinaryPadding,
        ["vo-bin-generated-equals-value"] = BinaryPadding,
        ["vo-bin-generated-list-contains"] = BinaryPadding,
        ["binary-in-array-span"] = BinaryPadding,
        ["binary-in-array-span-with-null"] = BinaryPadding,
        ["binary-not-in-array-span"] = BinaryPadding,
        ["binary-in-array-span-zero-excess-values"] = BinaryPadding,
        ["binary-equals-method-value"] = BinaryPadding,
        ["binary-not-equals-method-value"] = BinaryPadding,
        ["binary-equals-method-zero-excess-value"] = BinaryPadding,
        ["binary-columns-equals-method"] = BinaryPadding,
        ["binary-columns-equals-method-negated"] = BinaryPadding,
        ["binary-value-equals-method-column"] = BinaryPadding,
        ["time-out-of-day-equals"] = TimeOutOfDay,
        ["time-out-of-day-equals-method"] = TimeOutOfDay,
        ["time-out-of-day-not-equals-negative"] = TimeOutOfDay,
        ["time-out-of-day-less"] = TimeOutOfDay,
        ["time-out-of-day-greater"] = TimeOutOfDay,
        ["time-out-of-day-greater-or-equal-negative"] = TimeOutOfDay,
        ["time-out-of-day-less-or-equal-negative"] = TimeOutOfDay,
        ["time-out-of-day-value-on-left"] = TimeOutOfDay,
        ["time-out-of-day-negated-equals"] = TimeOutOfDay,
        ["time-out-of-day-in-mixed"] = TimeOutOfDay,
        ["time-out-of-day-not-in-only"] = TimeOutOfDay,
        ["int-key-sign-cast-equals-decimal-sign-boundary"] = SignOnlyCastDecimalValue,
        ["ordering-cast-only-key"] = OrderingSignOnlyCast,
        ["comparer-contravariant-object-comparer-contains"] = TranslatorFixGap,
        ["comparer-sorted-object-set-contains"] = TranslatorFixGap,
        ["column-datetime-to-offset-greater-or-equal"] = TranslatorFixColumnOffsetConversion,
        [OrdinalColumnEqualsRowId] = TranslatorFixUntranslatable,
        [OrdinalContainsValueRowId] = TranslatorFixUntranslatable,
    };

    /// <inheritdoc />
    /// <remarks>
    /// time の列と範囲の外の TimeSpan の行（SqlClient が SqlDbType.Time の範囲の外として断る）と、利用者の Equals(object) を持つ要素の行
    /// （SqlClient が利用者の型を <see cref="IConvertible"/> でないとして断る）。
    /// </remarks>
    protected override IReadOnlyDictionary<string, Type> KnownParameterRefusals { get; } =
        KnownRows
            .Where(pair => pair.Value == TimeOutOfDay)
            .Select(pair => KeyValuePair.Create(pair.Key, typeof(OverflowException)))
            // 手書きの operator ! は、EF Core の SQL Server プロバイダが bool の定数を値オブジェクトの変換に通してリテラルを書こうとし、
            // InvalidCastException で断る（理由は基底の CommonKnown の同じ行）
            .Append(
                KeyValuePair.Create(
                    TranslatorParityPredicateRows.ValueObjectUserNotOperator,
                    typeof(InvalidCastException)
                )
            )
            // 要素の型が object の並びの、利用者の Equals(object) を持つ要素は、ドライバが値を束縛できずに断る（理由は基底の CommonKnown の同じ行）
            .Append(KeyValuePair.Create(UserEqualsElementRowId, typeof(InvalidCastException)))
            .ToDictionary(StringComparer.Ordinal);

    /// <inheritdoc />
    /// <remarks>理由が <see cref="TimeOutOfDay"/>（SqlClient が断る）・<see cref="ColumnCast"/>（DB が桁あふれで断る）・<see cref="TranslatorFixUntranslatable"/>（EF Core が翻訳できずに断る）の行を、理由から機械的に選ぶ。</remarks>
    protected override IReadOnlySet<string> KnownRefusalsOnly { get; } =
        KnownRows
            .Where(pair => pair.Value is TimeOutOfDay or ColumnCast or TranslatorFixUntranslatable)
            .Select(pair => pair.Key)
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>整数の列と decimal の列の比較の割り切りの理由</summary>
    private const string ColumnCast =
        "整数の列と decimal の列の比較は、EF Core が整数の列を相手の列の型（decimal(10,2)）へ CAST し、整数部の桁が入らない行で桁あふれの例外になる（docs/code-generation-queries.ja.md「大文字小文字・空白・日付部品」の既知の割り切り）";

    /// <summary>time の列と範囲の外の TimeSpan の割り切りの理由</summary>
    private const string TimeOutOfDay =
        "EF Core 版は time の列と比べる値を列の型（time）で送り、SqlClient が 0〜24 時間未満の外の TimeSpan を範囲の外として断る（docs/code-generation-queries.ja.md「大文字小文字・空白・日付部品」の TimeSpan の既知の割り切り。SQL Server に TimeSpan をそのまま比べられる型は無く、パラメータの型を変えても直らない）";

    /// <summary>バイナリの比較の割り切りの理由</summary>
    private const string BinaryPadding =
        "EF Core 版は SQL Server の比べ方のままで、末尾の 0x00 だけが違うバイナリを等しいとみなす（docs/code-generation-queries.ja.md「大文字小文字・空白・日付部品」のバイナリの段落の既知の割り切り）";

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string> Known => KnownRows;

    /// <inheritdoc />
    /// <remarks>コンテナの既定の照合順序は大文字小文字を無視する。</remarks>
    protected override bool ComparesTextIgnoringCase => true;

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, BinaryColumnLength>? BinaryColumnLengths =>
        TranslatorParityRuntimeTestsBase.SqlServerBinaryColumnLengths;

    /// <inheritdoc />
    protected override async Task<ServiceProvider> CreateProviderAsync()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);
        await fixture.ApplyDdlAsync(TranslatorParityEfCoreFixtureDefinition.Build(), Ct);

        return new ServiceCollection()
            .AddGeneratedEfCoreRepositories(options =>
                options
                    .UseSqlServer(fixture.ConnectionString)
                    .IgnoreServiceProviderCacheLimit()
                    .AddInterceptors(BindingParameterCapture.EfCoreInterceptor)
            )
            .BuildServiceProvider();
    }

    /// <inheritdoc />
    protected override ServiceProvider CreateValueObjectProvider() =>
        ValueObjectBinding.CreateProvider(options =>
            options
                .UseSqlServer(fixture.ConnectionString)
                .IgnoreServiceProviderCacheLimit()
                .AddInterceptors(BindingParameterCapture.EfCoreInterceptor)
        );
}
