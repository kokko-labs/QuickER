using QuickER.Tests.GeneratedFixture;
using Xunit;

namespace QuickER.Tests.GeneratedTranslatorParityVoFixture;

/// <summary>
/// コミット済みフィクスチャ <c>TranslatorParityVoFixture.g.cs</c> が、現在のテンプレート・型解決から
/// 再生成したコードと文字列完全一致することを検証するドリフト検知テスト。
/// </summary>
/// <remarks>
/// 値の束縛の生成の表の値オブジェクトの列の行を 3 つの実装先（SQL Server・SQLite・インメモリ）で流すための生成物を固定する。
/// 再生成手順は <see cref="FixtureDriftHarness"/> の docstring と失敗メッセージを参照。
/// </remarks>
public sealed class TranslatorParityVoFixtureDriftTests
{
    /// <summary>
    /// 単一ソースの図・オプション（翻訳器の一致のフィクスチャと同じ図で値オブジェクトを有効にしたもの）から再生成した内容が、
    /// コミット済みフィクスチャと完全一致することを検証する。
    /// </summary>
    [Fact(
        DisplayName = "コミット済み翻訳器パリティの値オブジェクトのフィクスチャが現在のテンプレートからの再生成と完全一致する（ドリフト検知）"
    )]
    public void CommittedTranslatorParityVoFixture_MatchesRegeneratedOutput()
    {
        var diagram = TranslatorParityVoFixtureDefinition.Build();
        var (primary, byDialect) = TranslatorParityVoFixtureDefinition.ResolveColumnTypes(diagram);

        FixtureDriftHarness.VerifyOrRegenerate(
            diagram,
            primary,
            byDialect,
            TranslatorParityVoFixtureDefinition.Options,
            TranslatorParityVoFixtureDefinition.OutputFileName,
            "コミット済み翻訳器パリティの値オブジェクトのフィクスチャが現在のテンプレート出力と乖離しています。"
                + "TranslatorParityVoFixtureDefinition（翻訳器の一致の図で値オブジェクトを有効にしたもの）から再生成が必要です。"
        );
    }
}
