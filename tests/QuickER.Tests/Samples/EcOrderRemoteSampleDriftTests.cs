using System;
using System.IO;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedFixture;
using Xunit;

namespace QuickER.Tests.Samples;

/// <summary>
/// samples/ec-order-remote のチェックイン済み生成物（<c>EcOrderRemote.g.cs</c> / <c>EcOrderRemote.RemoteServer.g.cs</c> /
/// <c>EcOrderRemote.OpenApi.g.cs</c> / <c>EcOrderRemote.sql</c>）が、現在のテンプレート・DDL 生成器から再生成した内容と一致することを検証するドリフト検知テスト
/// </summary>
/// <remarks>
/// <para>
/// テスト1（生成コード）は <b>実 CLI</b> を呼ぶ（<c>quicker generate --provider sqlite --config quicker.json</c> 相当を
/// 一時フォルダへ実行し、チェックイン済みファイルとバイト比較する。設定ローダーの挙動を鏡実装で写すと、
/// ローダーを変えても本テストは緑のままになるため経路そのものを共有する）。リモートサービス生成と OpenAPI の変換は本体＋サーバー＋変換の
/// 3 ファイル出力のため、<b>出力ファイル構成（ファイル名一覧・順序込み）そのものもドリフト対象</b>とする
/// （RemoteServiceFixtureDriftTests と同じ思想。サーバーファイルの出力が意図せず消える回帰を検知する）。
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
public sealed class EcOrderRemoteSampleDriftTests
{
    /// <summary>サンプルディレクトリ（リポジトリ相対）</summary>
    private const string SampleDir = "samples/ec-order-remote";

    /// <summary>実 CLI が出力すべきファイル名一覧（順序込み。構成の乖離もドリフトとして検知する）</summary>
    private static readonly string[] ExpectedFileNames =
    [
        "EcOrderRemote.g.cs",
        "EcOrderRemote.RemoteServer.g.cs",
        "EcOrderRemote.OpenApi.g.cs",
    ];

    /// <summary>チェックイン済み DDL のリポジトリ相対パス</summary>
    private const string DdlRepoPath = SampleDir + "/EcOrderRemote.sql";

    /// <summary>
    /// テスト1: チェックイン済み生成コード 2 ファイル（本体＋リモートサーバー）が、実 CLI で
    /// 再生成した内容とファイル構成・内容ともに完全一致する
    /// </summary>
    [Fact(
        DisplayName = "サンプル生成コード（本体＋RemoteServer）が実 CLI の再生成と完全一致する（ドリフト検知）"
    )]
    public async Task CommittedSampleCode_MatchesRegeneratedOutput()
    {
        var generated = await SampleCliRunner.GenerateAsync(
            SampleDir,
            "EcOrderRemote.json",
            ExpectedFileNames,
            orderSensitive: true
        );

        foreach (var file in generated)
        {
            FixtureDriftHarness.VerifyOrRegeneratePackageSource(
                file.Content,
                SampleDir + "/Generated/" + file.FileName,
                $"サンプル生成コード {file.FileName} が現在の実 CLI 出力と乖離しています。"
                    + "samples/ec-order-remote の図・quicker.json から再生成が必要です。"
            );
        }
    }

    /// <summary>テスト2: チェックイン済み <c>EcOrderRemote.sql</c> が、実 CLI の <c>quicker ddl</c> が書いたバイトと一致する</summary>
    [Fact(
        DisplayName = "サンプル DDL EcOrderRemote.sql が実 CLI の quicker ddl の出力とバイトまで一致する（ドリフト検知）"
    )]
    public async Task CommittedSampleDdl_MatchesRegeneratedOutput() =>
        FixtureDriftHarness.VerifyOrRegenerateRepoBytes(
            await SampleCliRunner.GenerateDdlAsync(SampleDir, "EcOrderRemote.json"),
            DdlRepoPath,
            "サンプル DDL EcOrderRemote.sql が現在の実 CLI（quicker ddl）の出力と乖離しています。"
        );
}
