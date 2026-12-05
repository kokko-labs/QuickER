using QuickER.Tests.GeneratedFixture;
using Xunit;

namespace QuickER.Tests.GeneratedTranslatorParityEfCoreVoFixture;

/// <summary>
/// コミット済みフィクスチャ <c>TranslatorParityEfCoreVoFixture.g.cs</c> が、現在のテンプレート・型解決から
/// 再生成したコードと文字列完全一致することを検証するドリフト検知テスト
/// </summary>
/// <remarks>
/// 値の束縛の生成の表と述語の表の値オブジェクトの列の行を、SQL Server・SQLite の EF Core 版で流すための生成物を固定する。
/// 再生成手順は <see cref="FixtureDriftHarness"/> の docstring と失敗メッセージを参照。
/// </remarks>
public sealed class TranslatorParityEfCoreVoFixtureDriftTests
{
    /// <summary>
    /// 単一ソースの図・オプション（値オブジェクトを有効にした SQL Server の EF Core 版 Repository 単独）から再生成した内容が、
    /// コミット済みフィクスチャと完全一致することを検証する
    /// </summary>
    [Fact(
        DisplayName = "コミット済み翻訳器パリティ EF Core の値オブジェクトのフィクスチャが現在のテンプレートからの再生成と完全一致する（ドリフト検知）"
    )]
    public void CommittedTranslatorParityEfCoreVoFixture_MatchesRegeneratedOutput()
    {
        var diagram = TranslatorParityEfCoreVoFixtureDefinition.Build();
        var (primary, byDialect) = TranslatorParityEfCoreVoFixtureDefinition.ResolveColumnTypes(
            diagram
        );

        FixtureDriftHarness.VerifyOrRegenerate(
            diagram,
            primary,
            byDialect,
            TranslatorParityEfCoreVoFixtureDefinition.Options,
            TranslatorParityEfCoreVoFixtureDefinition.OutputFileName,
            "コミット済み翻訳器パリティ EF Core の値オブジェクトのフィクスチャが現在のテンプレート出力と乖離しています。"
                + "TranslatorParityEfCoreVoFixtureDefinition（値オブジェクトを有効にした SQL Server の EF Core 版 Repository 単独）から再生成が必要です。"
        );
    }
}
