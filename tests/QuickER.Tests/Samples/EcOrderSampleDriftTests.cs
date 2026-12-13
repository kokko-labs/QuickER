using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using QuickER.Cli;
using QuickER.Tests.GeneratedFixture;
using Xunit;

namespace QuickER.Tests.Samples;

/// <summary>
/// samples/ec-order のチェックイン済み生成物（<c>EcOrder.g.cs</c> / <c>EcOrder.g.md</c> / <c>EcOrder.sql</c>）が、
/// 現在のテンプレート・DDL 生成器から再生成した内容と一致することを検証するドリフト検知テスト
/// </summary>
/// <remarks>
/// <para>
/// テスト1・1b（生成コード・API ドキュメント）は <b>実 CLI</b> を呼ぶ
/// （<see cref="CliApp.InvokeAsync(string[], TextWriter, TextWriter)"/> で
/// <c>quicker generate --provider sqlite --config quicker.json --generate-api-docs</c> 相当を実行し、一時フォルダへ
/// 書き出された生成物とチェックイン済みファイルをバイト比較する）。設定ローダーの挙動（RepositoryDialects の補完・
/// <c>OutputPath</c> → <c>OutputFileName</c> の導出）を鏡実装で写すと、ローダーを変えても本テストは緑のままになり
/// 「チェックイン済み生成物は実 CLI が生成したものと同一」という主張が空文になるため、経路そのものを共有する。
/// </para>
/// <para>
/// テスト2（DDL）は同じ図から実 CLI の <c>quicker ddl</c>（README の案内と同じ形）が書いたバイトを照合する（BOM・改行まで）。
/// DDL は生成の日時を持たないので、何も伏せずに比べる。
/// </para>
/// <para>
/// 検証・再生成の実処理は既存フィクスチャと同じ <see cref="FixtureDriftHarness"/> の
/// <c>VerifyOrRegeneratePackageSource</c>（リポジトリ相対パスで任意ファイルを照合/再生成）に集約する。
/// テンプレート変更後の再生成手順は既存フィクスチャと同一の 1 コマンド
/// （<c>QUICKER_REGEN_FIXTURES=1</c> ＋ <c>--filter FullyQualifiedName~Drift</c>）に自然に乗る。
/// </para>
/// </remarks>
public sealed class EcOrderSampleDriftTests
{
    /// <summary>サンプルディレクトリ（リポジトリ相対）</summary>
    private const string SampleDir = "samples/ec-order";

    /// <summary>チェックイン済み生成物の置き場（リポジトリ相対）</summary>
    private const string GeneratedDir = SampleDir + "/EcOrderSample/Generated";

    /// <summary>CLI が出力すべきファイル名一覧（<c>--generate-api-docs</c> 込み＝コード＋英語正本ドキュメント）</summary>
    private static readonly string[] ExpectedFileNames = ["EcOrder.g.cs", "EcOrder.g.md"];

    /// <summary>チェックイン済み DDL のリポジトリ相対パス</summary>
    private const string DdlRepoPath = SampleDir + "/EcOrder.sql";

    /// <summary>
    /// テスト1: チェックイン済み <c>EcOrder.g.cs</c> が、実 CLI で再生成したコードと完全一致する
    /// </summary>
    [Fact(
        DisplayName = "サンプル生成コード EcOrder.g.cs が実 CLI の再生成と完全一致する（ドリフト検知）"
    )]
    public async Task CommittedSampleCode_MatchesRegeneratedOutput()
    {
        var generated = await GenerateSampleViaCliAsync();

        VerifyOrRegenerate(generated, "EcOrder.g.cs");
    }

    /// <summary>
    /// テスト1b: チェックイン済み <c>EcOrder.g.md</c>（<c>--generate-api-docs</c> 同梱出力）が、実 CLI で
    /// 再生成した API リファレンス Markdown と完全一致する
    /// </summary>
    [Fact(
        DisplayName = "サンプル API ドキュメント EcOrder.g.md が実 CLI の再生成と完全一致する（ドリフト検知）"
    )]
    public async Task CommittedSampleApiDocs_MatchesRegeneratedOutput()
    {
        var generated = await GenerateSampleViaCliAsync();

        VerifyOrRegenerate(generated, "EcOrder.g.md");
    }

    /// <summary>テスト2: チェックイン済み <c>EcOrder.sql</c> が、実 CLI の <c>quicker ddl</c> が書いたバイトと一致する</summary>
    [Fact(
        DisplayName = "サンプル DDL EcOrder.sql が実 CLI の quicker ddl の出力とバイトまで一致する（ドリフト検知）"
    )]
    public async Task CommittedSampleDdl_MatchesRegeneratedOutput() =>
        FixtureDriftHarness.VerifyOrRegenerateRepoBytes(
            await SampleCliRunner.GenerateDdlAsync(SampleDir, "EcOrder.json"),
            DdlRepoPath,
            "サンプル DDL EcOrder.sql が現在の実 CLI（quicker ddl）の出力と乖離しています。"
        );

    /// <summary>
    /// 実 CLI（<c>quicker generate --provider sqlite --config quicker.json --generate-api-docs</c>）で
    /// サンプルを再生成し、書き出された全ファイル（書き出し順）を返す
    /// </summary>
    private static Task<IReadOnlyList<GeneratedSampleFile>> GenerateSampleViaCliAsync() =>
        SampleCliRunner.GenerateAsync(
            SampleDir,
            "EcOrder.json",
            ExpectedFileNames,
            orderSensitive: false,
            // API リファレンス Markdown の同梱出力は quicker.json ではなく CLI フラグで指定する（サンプルの生成手順どおり）
            "--generate-api-docs"
        );

    /// <summary>指定ファイルをチェックイン済み生成物と照合（再生成モードでは上書き）する</summary>
    private static void VerifyOrRegenerate(
        IReadOnlyList<GeneratedSampleFile> generated,
        string fileName
    ) =>
        FixtureDriftHarness.VerifyOrRegeneratePackageSource(
            generated.Single(file => file.FileName == fileName).Content,
            GeneratedDir + "/" + fileName,
            $"サンプル生成物 {fileName} が現在の実 CLI 出力と乖離しています。"
                + "samples/ec-order の図・quicker.json から再生成が必要です。"
        );
}
