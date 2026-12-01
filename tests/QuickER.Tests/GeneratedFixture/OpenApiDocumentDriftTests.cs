using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.OpenApi;
using QuickER.Tests.TestSupport;
using QuickER.Tests.TestSupport.Engines;
using Xunit;
using RemoteService = QuickER.Tests.GeneratedRemoteServiceFixture;
using Sync = QuickER.Tests.GeneratedSyncFixture;
using SyncSqlServer = QuickER.Tests.GeneratedSyncFixture.Repositories.SqlServer;

namespace QuickER.Tests.GeneratedFixture;

/// <summary>
/// 生成サーバーのエンドポイントから ASP.NET Core の OpenAPI が作る説明書を、チェックインした承認ファイル
/// （<c>*.openapi.json</c>）と照合するドリフト検知テスト
/// </summary>
/// <remarks>
/// <para>
/// 説明書はテンプレートが宣言するメタデータ（操作・状態コード・本文の型・タグ・説明）と、変換（<c>AddGeneratedRemoteOpenApi</c>）
/// から決まる。テンプレートやパッケージの版を変えたら、差分を読んで意図どおりかを確かめてから書き直す（書き直しは承認であって
/// 検証ではない）。書き直しは生成フィクスチャと同じ環境変数で行う。
/// </para>
/// <para>
/// 承認ファイルは 2 本。<c>RemoteServiceFixture.openapi.json</c> は変換つきの説明書で、通信の形（名前・値オブジェクト・
/// 列挙・null・結果の型）まで固定する。<c>SyncFixture.openapi.json</c> は変換なしの説明書で、固定するのは路・操作・状態コードと、
/// 同期の路・生存確認の路が説明書に載らないことだけ（変換なしの本文の型は通信の形と合わないので、型の正しさは表明しない）。
/// 型の正しさは Integration の通信の照合が実際の要求・応答で確かめる。
/// </para>
/// <para>
/// 説明書の題と版は ASP.NET Core がアプリの名前から決めるので、テストの実行の形で変わらないよう固定の値へ置き換える。
/// 説明書の作成は起動したアプリでしか路を集めないので、127.0.0.1 の空きポートで起動する。
/// </para>
/// </remarks>
public sealed class OpenApiDocumentDriftTests
{
    /// <summary>書き直しの手順（失敗の文に添える）</summary>
    private static readonly string RegenerateSteps = RegenerationRequest.Command(
        ("tests/QuickER.Tests/QuickER.Tests.csproj", "Drift")
    );

    [Fact(DisplayName = "[OpenAPI] 変換つきの説明書（RemoteServiceFixture）は承認ファイルと同じ")]
    public async Task RemoteServiceFixture_TransformedDocument_MatchesApproval()
    {
        var document = await RenderAsync(
            services =>
                RemoteService.GeneratedSqliteRepositoryServiceCollectionExtensions.AddGeneratedSqliteRepositories(
                    services,
                    "Data Source=:memory:"
                ),
            app =>
                RemoteService.GeneratedRemoteEndpoints.MapGeneratedRemoteEndpoints(
                    app,
                    RemoteService.RemoteAccess.AllowAnonymous
                ),
            options =>
                RemoteService.GeneratedRemoteOpenApiExtensions.AddGeneratedRemoteOpenApi(options)
        );

        Verify("RemoteServiceFixture.openapi.json", document);
    }

    [Fact(
        DisplayName = "[OpenAPI] 変換なしの説明書（SyncFixture）は承認ファイルと同じ（路・操作・状態コードを固定し、同期と生存確認の路は載らない）"
    )]
    public async Task SyncFixture_UntransformedDocument_MatchesApproval()
    {
        var document = await RenderAsync(
            services =>
            {
                SyncSqlServer.GeneratedSqlServerRepositoryServiceCollectionExtensions.AddGeneratedSqlServerRepositories(
                    services,
                    "Server=127.0.0.1;Database=unused"
                );
                Sync.GeneratedSyncServiceCollectionExtensions.AddGeneratedDirectSyncSources(
                    services,
                    serverServiceKey: null
                );
            },
            app =>
                Sync.GeneratedRemoteEndpoints.MapGeneratedRemoteEndpoints(
                    app,
                    Sync.RemoteAccess.AllowAnonymous
                ),
            configure: null
        );

        // 同期の操作の路は {表}/SyncCeiling などの形（表の名前も Sync で始まるので、2 段目で見る）
        Assert.DoesNotMatch("/quicker/[^/\"]+/Sync", document);
        Assert.DoesNotContain("/health", document, StringComparison.OrdinalIgnoreCase);
        Verify("SyncFixture.openapi.json", document);
    }

    /// <summary>アプリを起動して説明書（OpenAPI 3.1 の JSON・改行は LF）を作る</summary>
    private static async Task<string> RenderAsync(
        Action<IServiceCollection> register,
        Action<WebApplication> map,
        Action<OpenApiOptions>? configure
    )
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddOpenApi(options =>
        {
            configure?.Invoke(options);
            options.AddDocumentTransformer(
                (document, _, _) =>
                {
                    document.Info = new OpenApiInfo
                    {
                        Title = "QuickER generated remote endpoints",
                        Version = "v1",
                    };
                    return Task.CompletedTask;
                }
            );
        });
        register(builder.Services);

        await using var app = builder.Build();
        map(app);
        await app.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            // ASP.NET Core の説明書の作成は、コンポーネントの名前を今のカルチャの比較で並べる（th-TH では Order_X と
            // OrderEntity の順が入れ替わる）。並びだけの違いで承認ファイルが割れないよう、作成と書き出しを不変のカルチャで行う
            // （変換が書く値＝decimal の範囲の文字列などは、生成コードが InvariantCulture で書くのでカルチャに依らない）
            using var invariant = new CultureScope("");
            var provider = app.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>("v1");
            var document = await provider.GetOpenApiDocumentAsync(
                TestContext.Current.CancellationToken
            );
            using var writer = new StringWriter();
            document.SerializeAsV31(new OpenApiJsonWriter(writer));

            return writer.ToString().ReplaceLineEndings("\n") + "\n";
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    /// <summary>GeneratedFixture フォルダの承認ファイルと照合する</summary>
    private static void Verify(string fileName, string document) =>
        GeneratedTextFile.Verify(
            Path.Combine(
                EngineRepository.Root(),
                "tests",
                "QuickER.Tests",
                "GeneratedFixture",
                fileName
            ),
            document,
            $"OpenAPI の説明書（{fileName}）",
            RegenerateSteps
        );
}
