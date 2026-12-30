using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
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
/// 変換つきの説明書には関係を 1 つ掛ける：生成の変換より前に、NULL 許容のスカラーの結果を null と値の <c>oneOf</c> へ書き換える
/// 変換（Microsoft.AspNetCore.OpenApi 11.0.0 が書く形の写し）を置いても、表記をそろえると承認ファイルと同じ。
/// テストのプロジェクトは Microsoft.OpenApi 2.x のホストしか動かせないので、3.x のホストが変換に渡す形をこの書き換えで作る。
/// 3.x にしかない形（参照のメディア型）はここでは作れない。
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

    [Fact(
        DisplayName = "[OpenAPI] 変換つきの説明書（RemoteServiceFixture）は承認ファイルと同じで、NULL 許容の結果を oneOf で書くホストの形でも同じ意味になる"
    )]
    public async Task RemoteServiceFixture_TransformedDocument_MatchesApproval()
    {
        var document = await RenderRemoteServiceAsync(hostWritesNullableResultsAsOneOf: false);

        Verify("RemoteServiceFixture.openapi.json", document);

        // 関係：ホストが NULL 許容のスカラーの結果を null と値の oneOf で書いても（ASP.NET Core 11 の形）、変換の後の説明書は
        // 表記をそろえると承認ファイルと同じ。oneOf の値の選択肢の date-time を消す腕（DateTime? の結果）を 2.x のホストで通す
        var oneOfHost = await RenderRemoteServiceAsync(hostWritesNullableResultsAsOneOf: true);

        Assert.NotEqual(document, oneOfHost);
        Assert.Equal(NormalizeNullAlternatives(document), NormalizeNullAlternatives(oneOfHost));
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

    /// <summary>RemoteServiceFixture の変換つきの説明書を作る（ホストの形の書き換えを生成の変換の前に置くかを選ぶ）</summary>
    private static Task<string> RenderRemoteServiceAsync(bool hostWritesNullableResultsAsOneOf) =>
        RenderAsync(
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
            {
                // 操作の変換は登録の順に走るので、ホストの形の書き換えは生成の変換より前に置く
                if (hostWritesNullableResultsAsOneOf)
                {
                    options.AddOperationTransformer(WriteNullableResultsAsOneOf);
                }

                RemoteService.GeneratedRemoteOpenApiExtensions.AddGeneratedRemoteOpenApi(options);
            }
        );

    /// <summary>
    /// 応答の本文の根が NULL 許容のスカラー（型の配列）なら、null と値の <c>oneOf</c> へ書き換える操作の変換
    /// </summary>
    /// <remarks>
    /// <para>
    /// Microsoft.AspNetCore.OpenApi 11.0.0（Microsoft.OpenApi 3.x）が、生成のエンドポイントの <c>DateTime?</c>・<c>double?</c>
    /// の結果を書く形の写し（net11.0 のホストで RemoteServiceFixture の説明書を作って測った形。説明は根に残る）。
    /// テストのプロジェクトは 2.x のホストしか動かせないので、生成の操作の変換が 3.x のホストで受け取る形をこの変換で作る。
    /// </para>
    /// <para>
    /// 配列・オブジェクトの結果は書き換えない（11.0.0 で RemoteServiceFixture の説明書に表れた違いはスカラーの結果の 2 つだけ）。
    /// </para>
    /// </remarks>
    private static Task WriteNullableResultsAsOneOf(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        foreach (
            var response in operation.Responses?.Values ?? Enumerable.Empty<IOpenApiResponse>()
        )
        {
            foreach (var media in response.Content?.Values ?? Enumerable.Empty<OpenApiMediaType>())
            {
                if (
                    media.Schema is OpenApiSchema { OneOf: null, Type: { } type } schema
                    && (type & JsonSchemaType.Null) != 0
                    && type != JsonSchemaType.Null
                    && (type & (JsonSchemaType.Array | JsonSchemaType.Object)) == 0
                )
                {
                    var description = schema.Description;
                    schema.Type = type & ~JsonSchemaType.Null;
                    schema.Description = null;
                    media.Schema = new OpenApiSchema
                    {
                        Description = description,
                        OneOf = [new OpenApiSchema { Type = JsonSchemaType.Null }, schema],
                    };
                }
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 説明書の JSON の表記をそろえたもの（キーを序数の順に並べ、null と値 1 つの <c>oneOf</c> を型の配列へ畳む）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 畳むのは、選択肢が <c>{"type": "null"}</c> と型を 1 つの文字列で持つ値の 2 つで、値の選択肢のキーが外側のキーと重ならない
    /// ときだけ（<c>$ref</c> の選択肢は型を持たないので畳まない）。JSON Schema として同じ意味の 2 つの書き方を 1 つにする。
    /// </para>
    /// </remarks>
    private static string NormalizeNullAlternatives(string document) =>
        Normalize(JsonNode.Parse(document))!
            .ToJsonString(new JsonSerializerOptions { WriteIndented = true });

    /// <summary>JSON の節の表記をそろえた写し（オブジェクトは <see cref="NormalizeObject"/> へ回す）</summary>
    private static JsonNode? Normalize(JsonNode? node) =>
        node switch
        {
            JsonObject obj => NormalizeObject(obj),
            JsonArray array => new JsonArray([.. array.Select(Normalize)]),
            _ => node?.DeepClone(),
        };

    /// <summary>オブジェクトのキーを序数の順に並べ、null と値 1 つの oneOf を型の配列へ畳んだ写し</summary>
    private static JsonObject NormalizeObject(JsonObject obj)
    {
        var properties = obj.ToDictionary(
            property => property.Key,
            property => Normalize(property.Value),
            StringComparer.Ordinal
        );

        if (
            properties.TryGetValue("oneOf", out var oneOf)
            && oneOf is JsonArray { Count: 2 } alternatives
            && alternatives.Count(IsNullType) == 1
            && alternatives.First(alternative => !IsNullType(alternative)) is JsonObject value
            && value["type"] is JsonValue scalar
            && scalar.TryGetValue<string>(out var typeName)
            && value.All(property => !properties.ContainsKey(property.Key))
        )
        {
            properties.Remove("oneOf");

            foreach (var (key, item) in value)
            {
                properties[key] = item?.DeepClone();
            }

            properties["type"] = new JsonArray("null", typeName);
        }

        return new JsonObject(
            properties
                .OrderBy(property => property.Key, StringComparer.Ordinal)
                .Select(property => KeyValuePair.Create(property.Key, property.Value))
        );

        static bool IsNullType(JsonNode? node) =>
            node is JsonObject { Count: 1 } only
            && only["type"] is JsonValue type
            && type.TryGetValue<string>(out var name)
            && name == "null";
    }

    /// <summary>アプリを起動して説明書（OpenAPI 3.1 の JSON・改行は LF）を作る</summary>
    internal static async Task<string> RenderAsync(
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
