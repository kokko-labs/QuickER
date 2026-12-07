using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedTranslatorParityFixture;
using QuickER.Tests.GeneratedTranslatorParityFixture.Repositories.SqlServer;
using QuickER.Tests.TestSupport;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// <see cref="TranslatorParityRuntimeTestsBase"/> の共通シナリオを、実 SQL Server（Testcontainers）の
/// QuickER 版 Repository へ流す派生
/// </summary>
/// <remarks>
/// SQL Server は型の違う列の間に外部キー制約を作れないため、DDL は
/// <see cref="TranslatorParityFixtureDefinition.BuildWithoutCrossTypeForeignKey"/> から作る
/// （生成コードのナビゲーションはそのまま使える）。
/// </remarks>
[Trait("Category", "Integration")]
[Trait("RequiresDocker", "true")]
[Collection(SqlServerContainerCollection.Name)]
[RuntimeCell(RuntimeFeatures.TranslatorOperator, RuntimeTarget.AdoSqlServer)]
[RuntimeCell(RuntimeFeatures.TranslatorParity, RuntimeTarget.AdoSqlServer)]
public sealed class TranslatorParityAdoSqlServerRuntimeTests(SqlServerContainerFixture fixture)
    : TranslatorParityRuntimeTestsBase
{
    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, BinaryColumnLength>? BinaryColumnLengths =>
        SqlServerBinaryColumnLengths;

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string> Known { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [TranslatorParityPredicateRows.EqualsMethodNullableNull] = EqualsNullValue,
            ["string-equals-ordinal-upper-case"] = OrdinalEqualsCollation,
            ["string-equals-ordinal-decomposed"] = OrdinalEqualsCollation,
            ["string-equals-ordinal-ignore-case-decomposed"] = OrdinalEqualsCollation,
            ["string-equals-ordinal-column"] = OrdinalEqualsCollation,
            ["string-equals-ordinal-ignore-case-column"] = OrdinalEqualsCollation,
        }
            .Concat(QuickErNegatedCompositeKnown)
            .ToDictionary(StringComparer.Ordinal);

    /// <summary>序数の StringComparison の Equals の行が割れる理由（SQL Server の照合順序）</summary>
    private const string OrdinalEqualsCollation =
        "StringComparison.Ordinal・OrdinalIgnoreCase の Equals は、SQL Server では列の照合順序（既定の ..._CI_AS は大文字小文字を区別せず、合成済みの文字と分解形を同じとみなす）で比べるので、大文字だけの違い・合成と分解の違いで序数の C# と割れる（docs/code-generation.md「Letter case, whitespace, and date parts」の SQL Server の照合順序の既知の割り切り。== と同じ比べ方）";

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, KnownRefusal> KnownRefusals =>
        QuickErTranslatorRefusals;

    protected override async Task<ServiceProvider> CreateProviderAsync()
    {
        Assert.SkipUnless(fixture.IsAvailable, fixture.UnavailableReason);
        await fixture.ResetSchemaAsync(Ct);
        await fixture.ApplyDdlAsync(
            TranslatorParityFixtureDefinition.BuildWithoutCrossTypeForeignKey(),
            Ct
        );

        return new ServiceCollection()
            .AddGeneratedSqlServerRepositories(fixture.ConnectionString)
            .BuildServiceProvider();
    }

    /// <inheritdoc />
    protected override ServiceProvider CreateValueObjectProvider() =>
        QuickER
            .Tests.GeneratedTranslatorParityVoFixture.Repositories.SqlServer.GeneratedSqlServerRepositoryServiceCollectionExtensions.AddGeneratedSqlServerRepositories(
                new ServiceCollection(),
                fixture.ConnectionString
            )
            .BuildServiceProvider();

    /// <summary>
    /// キー列と rowversion だけの表で、版を照合する UPDATE が新しい版を返し、古い版での更新を競合として拒むことを検証する
    /// </summary>
    /// <remarks>
    /// SQL Server ではこの表に代入できる列が無いため、UPDATE はキー列を自分自身へ代入する。行は更新されるので版は進み、
    /// 照合（<c>AND [row_ver] = @original_row_version</c>）と <c>OUTPUT INSERTED</c> はほかの表と同じに働く。
    /// </remarks>
    [Fact(
        DisplayName = "[翻訳パリティ/SQL Server] 更新できる列の無い版つきの表でも版の照合と競合の検出が働く"
    )]
    public async Task VersionOnlyTable_GuardsTheVersion()
    {
        await SetUpAsync();

        var tags = Repository<IVersionedTagRepository>();
        await tags.InsertAsync(new VersionedTagEntity { Name = "v" }, Ct);

        var first = (await tags.GetByIdAsync("v", Ct))!;
        var stale = (await tags.GetByIdAsync("v", Ct))!;
        var original = first.RowVer;

        (await tags.UpdateAsync(first, cancellationToken: Ct)).Should().BeTrue();
        first.RowVer.Should().NotEqual(original);

        var update = () => tags.UpdateAsync(stale, cancellationToken: Ct);
        (await update.Should().ThrowAsync<SaveConflictException>())
            .Which.Reason.Should()
            .Be(SaveConflictReason.Modified);
    }
}
