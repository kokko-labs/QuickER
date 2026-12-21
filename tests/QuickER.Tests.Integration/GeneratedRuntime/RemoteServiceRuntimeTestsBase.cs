using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedRemoteServiceFixture;
using QuickER.Tests.Integration;
using QuickER.Tests.TestSupport;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// リモートサービス生成（GenerateRemoteServices）の生成物を、実 HTTP（Kestrel を 127.0.0.1 の空きポートで起動）＋
/// 実 SQLite（一時ファイル DB・Docker 不要＝CI 常時実行）の 3 階層構成で end-to-end 検証するパリティスイートの共通基底
/// </summary>
/// <remarks>
/// <para>
/// サーバー側は生成された <c>MapGeneratedRemoteEndpoints</c>＋実体リポジトリ（派生がQuickER の SqliteRepository 版と
/// EF Core 版を差し替える）、クライアント側は生成された <c>AddGeneratedHttpRemoteRepositories</c> の
/// <c>Http{Entity}RemoteRepository</c> だけを使う＝利用者が組む 3 階層とまったく同じ経路で検証する。
/// </para>
/// <para>
/// 検証の柱: (1) 名前付きクエリの全形（DSL・VO 型引数・IN・射影・スカラー・自由 SQL・manual）が HTTP 越しに同じ結果を返す、
/// (2) HTTP 固有の振る舞い（400・413・500 の分類と OnServerError フック・HttpClient の登録の形と寿命・ページング引数の検査）。
/// リモート面の CRUD・グラフ保存（保存後の RowState 確定）・SaveConflictException の型の復元・null の引数と要素の扱いは、
/// 実装先の一致のシナリオ（<c>remote-crud-round-trip</c>・<c>remote-save-round-trip</c>・
/// <c>save-missing-row-conflicts-unless-insert-when-missing</c>・<c>null-argument-is-refused</c>・
/// <c>remote-save-writes-back-hook-values</c>）が直結の 3 つとリモートの 2 つの実装先で見る。
/// </para>
/// </remarks>
[Trait("Category", "Integration")]
public abstract class RemoteServiceRuntimeTestsBase : IAsyncLifetime
{
    /// <summary>テスト全体で使うキャンセルトークン</summary>
    protected static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    /// <summary>各テストが読み書きする一時ファイル DB</summary>
    private readonly SqliteTempDatabase _db = SqliteTempDatabase.Create();

    /// <summary>in-process 起動した Kestrel サーバー</summary>
    private InProcessRemoteServer? _server;

    /// <summary>HTTP クライアント実装を登録した DI コンテナ</summary>
    private ServiceProvider? _clientProvider;

    /// <summary>生成クライアントの要求と応答を記録し、説明書と照らす（説明書と通信の一致の照合）</summary>
    private readonly OpenApiWireCheck _wire = new(nameof(RemoteServiceFixtureDefinition));

    /// <summary>記録のハンドラを通す生成クライアントの HttpClient</summary>
    private HttpClient? _wireClient;

    /// <summary>サーバー側 DI へ実体リポジトリ群を登録する（QuickER = AddGeneratedSqliteRepositories / EF Core = AddGeneratedEfCoreRepositories）</summary>
    protected abstract void ConfigureServerRepositories(
        IServiceCollection services,
        string connectionString
    );

    /// <summary>スキーマ作成 → Kestrel 起動（空きポート）→ HTTP クライアント DI 構築を行う</summary>
    public async ValueTask InitializeAsync()
    {
        await _db.ApplyDdlAsync(RemoteServiceFixtureDefinition.Build(), Ct);

        _server = await InProcessRemoteServer.StartAsync(
            services => ConfigureServerRepositories(services, _db.ReadWriteCreateConnectionString),
            app => app.MapGeneratedRemoteEndpoints(RemoteAccess.AllowAnonymous),
            Ct,
            openApi: options => options.AddGeneratedRemoteOpenApi()
        );

        // 生成クライアントは記録のハンドラを通す（後片付けで、送り受けした JSON を説明書のスキーマと照らす）
        _wireClient = _wire.CreateClient(_server.BaseAddress(RemotePaths.DefaultPrefix));
        _clientProvider = new ServiceCollection()
            .AddGeneratedHttpRemoteRepositories(_ => _wireClient)
            .BuildServiceProvider();
    }

    /// <summary>クライアント側の顧客リモート面を解決する</summary>
    private ICustomerRemoteRepository Customers =>
        _clientProvider!.GetRequiredService<ICustomerRemoteRepository>();

    /// <summary>クライアント側の注文リモート面を解決する</summary>
    private IOrderRemoteRepository Orders =>
        _clientProvider!.GetRequiredService<IOrderRemoteRepository>();

    /// <summary>注文日時の最大（シードの注文 11 の placed_at。小数秒を持つ素の DateTime）</summary>
    private static readonly DateTime LatestPlacedAt = new(
        2026,
        3,
        4,
        5,
        6,
        7,
        890,
        DateTimeKind.Unspecified
    );

    /// <summary>共通のシードデータ（customers: 1=Alice, 2=Bob / orders: 4 件・placed_at は 2 件）を HTTP 経由で投入する</summary>
    private async Task SeedAsync()
    {
        await Customers.InsertAsync(NewCustomer(1, "Alice"), Ct);
        await Customers.InsertAsync(NewCustomer(2, "Bob"), Ct);
        await Orders.InsertAsync(
            NewOrder(
                10,
                1,
                100m,
                "apple pie",
                new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Unspecified)
            ),
            Ct
        );
        await Orders.InsertAsync(NewOrder(11, 1, 50m, "banana", LatestPlacedAt), Ct);
        await Orders.InsertAsync(NewOrder(12, 2, 200m, "apple juice"), Ct);
        await Orders.InsertAsync(NewOrder(13, 1, 75m, null), Ct);
    }

    /// <summary>顧客エンティティを組み立てる</summary>
    private static CustomerEntity NewCustomer(int id, string name) =>
        new() { CustomerId = CustomerIdValue.Create(id), Name = NameValue.Create(name) };

    /// <summary>注文エンティティを組み立てる</summary>
    private static OrderEntity NewOrder(
        int orderId,
        int customerId,
        decimal amount,
        string? memo,
        DateTime? placedAt = null
    ) =>
        new()
        {
            OrderId = OrderIdValue.Create(orderId),
            CustomerId = CustomerIdValue.Create(customerId),
            Amount = AmountValue.Create(amount),
            Memo = memo is null ? null : MemoValue.Create(memo),
            PlacedAt = placedAt is { } placed ? PlacedAtValue.Create(placed) : null,
        };

    /// <summary>3. 名前付きクエリ（DSL 一覧＋ページング・件数・単一）が HTTP 越しに同じ結果を返す</summary>
    [Fact(DisplayName = "[RemoteService] 3: DSL クエリ（一覧・件数・単一）が HTTP 越しに機能する")]
    public async Task DslQueries_WorkOverHttp()
    {
        await SeedAsync();

        // 顧客 1 の注文は 13, 11, 10（注文ID降順）。skip=1, take=2 → 11, 10
        var window = await Orders.GetByCustomerAsync(1, take: 2, skip: 1, Ct);
        window.Select(o => o.OrderId.Value).Should().Equal(11, 10);

        (await Orders.CountByCustomerAsync(1, Ct)).Should().Be(3);
        (await Orders.CountByCustomerAsync(999, Ct)).Should().Be(0);

        var top = await Orders.FindTopAsync(Ct);
        top!.OrderId.Value.Should().Be(13);
    }

    /// <summary>
    /// 3b. 一緒に取るナビゲーション（Include）のある名前付きクエリだけが、応答に親参照を載せる。汎用の GetAll・GetById の
    /// 本文には親参照のキーが無く、Include のクエリの本文には読んだ親がある（子の一覧の行は読んでいない親参照を運ばない）。
    /// 生成クライアントで読むと親が戻り、送り受けした JSON は後片付けで説明書と照らす
    /// </summary>
    [Fact(
        DisplayName = "[RemoteService] 3b: Include のクエリだけが応答に親参照を載せ、生成クライアントが親を読み戻す"
    )]
    public async Task IncludeQueries_CarryParentReferencesOverHttp()
    {
        await SeedAsync();
        await _clientProvider!
            .GetRequiredService<IOrderLineRemoteRepository>()
            .InsertAsync(
                new OrderLineEntity
                {
                    LineId = LineIdValue.Create(100),
                    OrderId = OrderIdValue.Create(10),
                    ItemName = ItemNameValue.Create("pen"),
                    Quantity = QuantityValue.Create(2),
                },
                Ct
            );

        var baseUrl = _server!.BaseUrl;
        using var raw = new HttpClient();

        async Task<System.Text.Json.JsonElement> PostAsync(string operation, string? body)
        {
            using var content = body is null
                ? null
                : new StringContent(body, System.Text.Encoding.UTF8, "application/json");
            using var response = await raw.PostAsync(
                $"{baseUrl}/quicker/Order/{operation}",
                content,
                Ct
            );
            response.StatusCode.Should().Be(HttpStatusCode.OK, operation);

            return System
                .Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct))
                .RootElement.Clone();
        }

        static bool HasCustomer(System.Text.Json.JsonElement row) =>
            row.TryGetProperty("Customer", out _);

        // 汎用の口は親参照を運ばない（[JsonIgnore] のまま）
        (await PostAsync("GetAll", null))
            .EnumerateArray()
            .Count(HasCustomer)
            .Should()
            .Be(0);
        HasCustomer(await PostAsync("GetById", "{\"Id\":10}")).Should().BeFalse();

        // Include のクエリは読んだ親を運ぶ
        var list = await PostAsync(
            "GetByCustomerWithCustomer",
            "{\"CustomerId\":1,\"Take\":10,\"Skip\":0}"
        );
        list.EnumerateArray()
            .Should()
            .OnlyContain(row =>
                row.GetProperty("Customer").GetProperty("CustomerId").GetInt32() == 1
            );
        var single = await PostAsync("FindWithCustomerAndLines", "{\"OrderId\":10}");
        single.GetProperty("Customer").GetProperty("Name").GetString().Should().Be("Alice");
        single
            .GetProperty("OrderLines")
            .EnumerateArray()
            .Should()
            .ContainSingle()
            .Which.TryGetProperty("Order", out _)
            .Should()
            .BeFalse("子の一覧の行は読んでいない親参照を運ばない");

        // 生成クライアントは親を読み戻す
        var orders = await Orders.GetByCustomerWithCustomerAsync(
            1,
            take: 10,
            cancellationToken: Ct
        );
        orders.Select(o => o.OrderId.Value).Should().Equal(13, 11, 10);
        orders.Should().OnlyContain(o => o.Customer.Name.Value == "Alice");
        var order = await Orders.FindWithCustomerAndLinesAsync(10, Ct);
        order!.Customer.CustomerId.Value.Should().Be(1);
        order.OrderLines.Select(l => l.LineId.Value).Should().Equal(100);
        (await Orders.FindWithCustomerAndLinesAsync(999, Ct)).Should().BeNull();
    }

    /// <summary>4. VO 型引数・IN（リスト）・文字列一致のクエリが HTTP 越しに機能する</summary>
    [Fact(DisplayName = "[RemoteService] 4: VO 型引数・IN・LIKE クエリが HTTP 越しに機能する")]
    public async Task TypedAndListQueries_WorkOverHttp()
    {
        await SeedAsync();

        // VO 型引数（列参照型付け）: エンベロープの VO は JSON コンバータで内包値として運ばれる
        var typed = await Orders.GetByCustomerTypedAsync(CustomerIdValue.Create(1), Ct);
        typed.Select(o => o.OrderId.Value).Should().Equal(10, 11, 13);

        // IN（VO 列×リストパラメータ）
        var byIds = await Orders.GetByIdsAsync([10, 12, 999], Ct);
        byIds.Select(o => o.OrderId.Value).Should().BeEquivalentTo([10, 12]);
        (await Orders.GetByIdsAsync([], Ct)).Should().BeEmpty();

        // LIKE（部分一致）
        var apples = await Orders.SearchMemoAsync("apple", Ct);
        apples.Select(o => o.OrderId.Value).Should().BeEquivalentTo([10, 12]);
    }

    /// <summary>5. 射影・スカラー（数・日時）・自由 SQL・manual クエリが HTTP 越しに機能する</summary>
    /// <remarks>
    /// <para>
    /// 日時のスカラーの応答の説明書の照合は分岐の軸の台帳の項目 m6-no2 の照らす先。
    /// </para>
    /// </remarks>
    [Fact(
        DisplayName = "[RemoteService] 5: 射影・スカラー・自由 SQL・manual が HTTP 越しに機能する"
    )]
    public async Task ProjectionScalarAndManualQueries_WorkOverHttp()
    {
        await SeedAsync();

        // 射影（DTO 一覧）
        var rows = await Orders.GetSummariesAsync(1, take: 2, skip: 0, Ct);
        rows.Should().HaveCount(2);
        rows.Select(r => r.Amount!.Value).Should().Equal(75m, 50m);

        // スカラー（自由 SQL・該当なしは null）
        (await Orders.SumAmountsAsync(1, Ct))
            .Should()
            .Be(225m);
        (await Orders.SumAmountsAsync(999, Ct)).Should().BeNull();

        // スカラーの日時（応答の根が素の DateTime?。説明書の照合は時差の無い値を format なしの文字列と照らす）
        (await Orders.LatestPlacedAtAsync(Ct))
            .Should()
            .Be(LatestPlacedAt);

        // 自由 SQL の IN 展開
        var raw = await Orders.GetByIdsRawAsync([12, 10], Ct);
        raw.Select(o => o.OrderId.Value).Should().Equal(10, 12);

        // manual（サーバー側 partial 実装へ委譲される）
        var first = await Orders.SpecialLookupAsync(1, Ct);
        first!.OrderId.Value.Should().Be(10);
    }

    /// <summary>
    /// 8. 自由 SQL 名前付きクエリの 3 戻り形（単一・件数・射影）が HTTP 越しに正しい値を返す。
    /// ローカル実行（NamedQuery 系）とは別に、リモート面のメソッドがサーバーへ転送され自由 SQL を実行することを確認する
    /// </summary>
    [Fact(
        DisplayName = "[RemoteService] 8: 自由 SQL クエリ（単一・件数・射影）が HTTP 越しに機能する"
    )]
    public async Task RawSqlQueries_WorkOverHttp()
    {
        await SeedAsync();

        // 単一（自由 SQL・最大 order_id）: 注文 13 が最新
        var top = await Orders.FindTopRawAsync(Ct);
        top!.OrderId.Value.Should().Be(13);

        // 件数（自由 SQL・SELECT COUNT）: 顧客 1 の注文は 3 件・存在しない顧客は 0
        (await Orders.CountByCustomerRawAsync(1, Ct))
            .Should()
            .Be(3);
        (await Orders.CountByCustomerRawAsync(999, Ct)).Should().Be(0);

        // 射影（自由 SQL・OrderMemoRow）: 顧客 1 の注文を order_id 昇順（10, 11, 13）で返す
        var rows = await Orders.GetMemoRowsRawAsync(1, Ct);
        rows.Select(r => r.OrderId).Should().Equal(10, 11, 13);
        rows.Select(r => r.Memo).Should().Equal("apple pie", "banana", null);
    }

    /// <summary>
    /// 9. AddGeneratedHttpRemoteRepositories の HttpClient ファクトリ形オーバーロード
    /// （<c>Func&lt;IServiceProvider, HttpClient&gt;</c> を直接渡す公開入口）でも解決でき、1 往復できる
    /// </summary>
    [Fact(
        DisplayName = "[RemoteService] 9: HttpClient ファクトリ形オーバーロードで解決し 1 往復できる"
    )]
    public async Task HttpClientFactoryOverload_ResolvesAndRoundTrips()
    {
        var baseUrl = _server!.BaseUrl;

        // ファクトリ版は「prefix を含み末尾スラッシュ付き」の BaseAddress を持つ HttpClient を供給する契約
        using var provider = new ServiceCollection()
            .AddGeneratedHttpRemoteRepositories(_ => new HttpClient
            {
                BaseAddress = new Uri($"{baseUrl}/quicker/"),
            })
            .BuildServiceProvider();

        var customers = provider.GetRequiredService<ICustomerRemoteRepository>();

        await customers.InsertAsync(NewCustomer(1, "Alice"), Ct);
        (await customers.GetByIdAsync(CustomerIdValue.Create(1), Ct))!
            .Name.Value.Should()
            .Be("Alice");
    }

    /// <summary>
    /// 10. 一般例外の 500 経路で partial 拡張点 OnServerError が発火する
    /// （テスト側の partial 実装＝<see cref="GeneratedRemoteEndpoints"/> の別パートが受け取る）
    /// </summary>
    [Fact(DisplayName = "[RemoteService] 10: 500 経路で OnServerError フックが発火する")]
    public async Task ServerError_InvokesOnServerErrorHook()
    {
        await Customers.InsertAsync(NewCustomer(1, "Hook"), Ct);
        var before = GeneratedRemoteEndpoints.ServerErrorHookCallCount;

        // 同一主キーの再挿入は DB の一意制約違反＝サーバー側の一般例外→ HTTP 500 になる
        var act = () => Customers.InsertAsync(NewCustomer(1, "Hook"), Ct);

        await act.Should().ThrowAsync<RemoteRepositoryException>();

        // 静的カウンタは並列実行される派生スイート間で共有されるため、増分（>= 1）で検証する
        GeneratedRemoteEndpoints.ServerErrorHookCallCount.Should().BeGreaterThan(before);
    }

    /// <summary>
    /// 11. OnServerError フックの実装が例外を投げても、元例外の 500 応答（RemoteError JSON）は失われない
    /// （フックの例外はサーバー側で隔離・ログされ、クライアントは元のメッセージを受け取る）
    /// </summary>
    [Fact(
        DisplayName = "[RemoteService] 11: OnServerError フックが例外を投げても元の 500 応答が失われない"
    )]
    public async Task ServerErrorHookException_DoesNotReplaceOriginalErrorResponse()
    {
        await Customers.InsertAsync(NewCustomer(1, "Hook"), Ct);

        var baseUrl = _server!.BaseUrl;

        // 「フックが投げるモード」はリクエストヘッダでスコープする（静的フラグにすると並列実行される派生スイートへ漏れる）
        using var client = new HttpClient { BaseAddress = new Uri($"{baseUrl}/quicker/") };
        client.DefaultRequestHeaders.Add(GeneratedRemoteEndpoints.ThrowInHookHeaderName, "1");

        using var provider = new ServiceCollection()
            .AddGeneratedHttpRemoteRepositories(_ => client)
            .BuildServiceProvider();

        var customers = provider.GetRequiredService<ICustomerRemoteRepository>();
        var throwsBefore = GeneratedRemoteEndpoints.ServerErrorHookThrowCount;

        // 同一主キーの再挿入＝サーバー側の一般例外→ HTTP 500（このリクエストではフックも例外を投げる）
        var act = () => customers.InsertAsync(NewCustomer(1, "Hook"), Ct);

        var thrown = (await act.Should().ThrowAsync<RemoteRepositoryException>()).Which;
        thrown.StatusCode.Should().Be(500);

        // フックの例外が素通りしていれば RemoteError JSON 自体が書かれず、クライアントは
        // 「本文を読めなかった」ときの文言（The remote call failed …）へ退化する。ここではボディが
        // 書かれたこと＝サーバー側の 500 応答（既定では詳細非公開の固定文言＋相関 ID）が届いたことを見る
        thrown.Message.Should().NotContain("The remote call failed");
        thrown
            .CorrelationId.Should()
            .NotBeNullOrEmpty("既定の 500 は相関 ID を伴う＝RemoteError 本文が書かれている");

        // このリクエストのフックが実際に投げたこと（＝隔離が効いた経路を通ったこと）も確認する
        GeneratedRemoteEndpoints.ServerErrorHookThrowCount.Should().BeGreaterThan(throwsBefore);
    }

    /// <summary>
    /// 12. ベースアドレス版で作られる共有 HttpClient は DI コンテナが所有し、provider の破棄と同時に破棄される
    /// （取得済みリポジトリの呼び出しは ObjectDisposedException になる＝コンテナ所有資源の標準的な意味論）
    /// </summary>
    [Fact(
        DisplayName = "[RemoteService] 12: ベースアドレス版の共有 HttpClient は provider 破棄で破棄される"
    )]
    public async Task BaseAddressOverload_SharedHttpClientIsDisposedWithProvider()
    {
        var baseUrl = _server!.BaseUrl;
        var provider = new ServiceCollection()
            .AddGeneratedHttpRemoteRepositories($"{baseUrl}/quicker")
            .BuildServiceProvider();

        var customers = provider.GetRequiredService<ICustomerRemoteRepository>();

        // 破棄前は共有 HttpClient が生きており 1 往復できる
        (await customers.GetAllAsync(Ct))
            .Should()
            .BeEmpty();

        provider.Dispose();

        var act = () => customers.GetAllAsync(Ct);

        await act.Should().ThrowAsync<ObjectDisposedException>();
    }

    /// <summary>
    /// 13・14. 生成サーバーが解釈できない要求の本文の扱い（不正 JSON・空の本文・Content-Type の無い要求はハンドラの要求の解釈の失敗＝400
    /// （RemoteError.Type="BadRequest"）、JSON でない Content-Type の要求はルーティングが本文なしの 415）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 生成クライアントは必ず正しい JSON を <c>application/json</c> で送るため、壊れた要求は素の HttpClient で直接送る。
    /// どの行も、断った要求が行を作らないことも確かめる。
    /// </para>
    /// <para>
    /// 415 は、エンドポイントの受け付ける型のメタデータ（<c>Accepts</c>・OpenAPI の説明書の <c>requestBody</c> の出どころ）を見た Minimal API の
    /// ルーティングがハンドラの前に返すので、RemoteError の本文を持たない（docs/code-generation-remote.md「Remote services (--generate-remote-services)」の
    /// 400 の分類の段落）。
    /// </para>
    /// </remarks>
    /// <param name="shape">要求の形の名前</param>
    /// <param name="body">本文</param>
    /// <param name="mediaType">Content-Type（null は Content-Type の見出しなし）</param>
    /// <param name="expected">期待する状態コード</param>
    [Theory(
        DisplayName = "[RemoteService] 13・14: 解釈できない要求の本文は 400（BadRequest）か 415 になる"
    )]
    [InlineData("malformed-json", "{\"broken", "application/json", HttpStatusCode.BadRequest)]
    [InlineData("empty-body", "", "application/json", HttpStatusCode.BadRequest)]
    [InlineData(
        "no-content-type",
        "{\"Entity\":{\"CustomerId\":1,\"Name\":\"a\"}}",
        null,
        HttpStatusCode.BadRequest
    )]
    [InlineData(
        "text-plain",
        "{\"Entity\":{\"CustomerId\":1,\"Name\":\"a\"}}",
        "text/plain",
        HttpStatusCode.UnsupportedMediaType
    )]
    public async Task UninterpretableBody_IsRefused(
        string shape,
        string body,
        string? mediaType,
        HttpStatusCode expected
    )
    {
        var baseUrl = _server!.BaseUrl;

        using var raw = new HttpClient();
        using var content = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(body));

        if (mediaType is not null)
        {
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(
                mediaType
            )
            {
                CharSet = "utf-8",
            };
        }

        using var response = await raw.PostAsync($"{baseUrl}/quicker/Customer/Insert", content, Ct);

        response.StatusCode.Should().Be(expected, "要求の形 {0}", shape);

        if (expected == HttpStatusCode.BadRequest)
        {
            var error = await response.Content.ReadFromJsonAsync<RemoteError>(Ct);
            error!
                .Type.Should()
                .Be(
                    "BadRequest",
                    "要求の解釈の失敗は BadRequest として分類される（要求の形 {0}）",
                    shape
                );
        }
        else
        {
            (await response.Content.ReadAsStringAsync(Ct))
                .Should()
                .BeEmpty(
                    "ルーティングの 415 はハンドラの前に返り、RemoteError の本文を持たない（要求の形 {0}）",
                    shape
                );
        }

        (await Customers.GetAllAsync(Ct))
            .Should()
            .BeEmpty("断った要求は行を作らない（要求の形 {0}）", shape);
    }

    /// <summary>
    /// 15. VO の制約違反（NameValue は最大 50 文字）はデシリアライズ中の ValueObjectValidationException になるが、
    /// これもリクエスト解釈の失敗＝400 として分類される（従来は 500 だった）
    /// </summary>
    [Fact(DisplayName = "[RemoteService] 15: VO 制約違反のボディは 400（BadRequest）になる")]
    public async Task ValueObjectViolationInBody_ReturnsBadRequest()
    {
        var baseUrl = _server!.BaseUrl;

        // NameValue の上限は 50 文字。生成クライアントでは VO 生成時点で弾かれるため素の HttpClient で送る
        var tooLong = new string('a', 51);
        using var raw = new HttpClient();
        using var content = new StringContent(
            $"{{\"Entity\":{{\"CustomerId\":1,\"Name\":\"{tooLong}\"}}}}",
            System.Text.Encoding.UTF8,
            "application/json"
        );
        using var response = await raw.PostAsync($"{baseUrl}/quicker/Customer/Insert", content, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var error = await response.Content.ReadFromJsonAsync<RemoteError>(Ct);
        error!.Type.Should().Be("BadRequest");

        // 400 で終わっているため行は作られていない
        (await Customers.GetAllAsync(Ct))
            .Should()
            .BeEmpty();
    }

    /// <summary>
    /// 16. リクエストボディのサイズ上限超過（Kestrel の BadHttpRequestException）はステータスが素通しされ 413 になる
    /// （汎用 catch に落ちて 500 へ化けていた不具合の回帰防止）。上限を小さく設定した専用サーバーを別途起動して観測する
    /// </summary>
    /// <remarks>
    /// Kestrel は上限超過を検知した時点で本文の受信を打ち切るため、フルスイート並列実行などタイミング次第では
    /// クライアントが 413 応答を読み取る前に接続リセット（<see cref="HttpRequestException"/>）を観測し得る
    /// （タイミング依存の正常系）。どちらの形でも「上限超過の書き込みが拒否され 500 に化けない」という契約は
    /// 成立しているため、両方を合格とする。
    /// </remarks>
    [Fact(
        DisplayName = "[RemoteService] 16: ボディサイズ上限超過は 413 で拒否される（500 にならない・送信中断も可）"
    )]
    public async Task RequestBodyTooLarge_PassesThroughStatusCode()
    {
        await using var server = await InProcessRemoteServer.StartAsync(
            services => ConfigureServerRepositories(services, _db.ReadWriteCreateConnectionString),
            app => app.MapGeneratedRemoteEndpoints(RemoteAccess.AllowAnonymous),
            Ct,
            builder =>
                builder.WebHost.ConfigureKestrel(options =>
                    options.Limits.MaxRequestBodySize = 1024
                )
        );

        var baseUrl = server.BaseUrl;

        // 上限 1KB を確実に超える JSON ボディ（形としては正しい JSON）
        var payload = $"{{\"Entity\":{{\"CustomerId\":1,\"Name\":\"{new string('a', 4096)}\"}}}}";
        using var raw = new HttpClient();
        using var content = new StringContent(
            payload,
            System.Text.Encoding.UTF8,
            "application/json"
        );

        try
        {
            using var response = await raw.PostAsync(
                $"{baseUrl}/quicker/Customer/Insert",
                content,
                Ct
            );

            response
                .StatusCode.Should()
                .Be(
                    HttpStatusCode.RequestEntityTooLarge,
                    "BadHttpRequestException が持つステータスコードを素通しする"
                );
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            // 413 が読めない場合は送信中断＝接続リセット（拒否されたこと自体は成立している）。
            // 負荷並列時は HTTP スタックが下位のソケット例外（IOException）をそのまま伝播する枝も観測される
        }

        await server.StopAsync(Ct);
    }

    /// <summary>
    /// 17. 必須フィールドを省いたボディ（<c>{}</c>）は 400（BadRequest）になる。エンベロープは positional record のため
    /// 欠落メンバは既定の null のまま通ってしまい、従来はリポジトリ奥の null 引数例外＝500 に化けていた経路の回帰防止
    /// </summary>
    /// <remarks>
    /// CRUD のエンベロープだけでなく、重複事前チェック（CheckUniqueness）・参照の照会（CheckReferences）と参照型パラメータを持つ名前付きクエリも
    /// 同じ規則で 400 になる（これらは per-entity のマップを組み立てるモデルビルダー側が包む。以前は素通しで 500 だった）。
    /// </remarks>
    [Theory(DisplayName = "[RemoteService] 17: 必須フィールドを省いた {} のボディは 400 になる")]
    [InlineData("Customer/Insert")]
    [InlineData("Customer/Update")]
    [InlineData("Customer/Save")]
    [InlineData("Customer/SaveMany")]
    [InlineData("Customer/CheckUniqueness")]
    [InlineData("Customer/CheckReferences")]
    [InlineData("Order/SearchMemo")]
    [InlineData("Order/GetByIds")]
    [InlineData("Order/GetByCustomerTyped")]
    public async Task BodyMissingRequiredField_ReturnsBadRequest(string operation)
    {
        var baseUrl = _server!.BaseUrl;

        // 生成クライアントは必ず全フィールドを送るため、欠落したボディは素の HttpClient で直接送る
        using var raw = new HttpClient();
        using var content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
        using var response = await raw.PostAsync($"{baseUrl}/quicker/{operation}", content, Ct);

        response
            .StatusCode.Should()
            .Be(HttpStatusCode.BadRequest, "必須フィールドの欠落はクライアント側の不備＝400");

        var error = await response.Content.ReadFromJsonAsync<RemoteError>(Ct);
        error!.Type.Should().Be("BadRequest");

        // 400 で終わっているため行は作られていない
        (await Customers.GetAllAsync(Ct))
            .Should()
            .BeEmpty();
    }

    /// <summary>
    /// 18. 参照型キー（このフィクスチャの主キーは値オブジェクト）を省いたボディも 400 になる
    /// （キーの型が値型の場合は省略形が無いため素通しする＝この検証は参照型キー限定）
    /// </summary>
    [Theory(DisplayName = "[RemoteService] 18: 参照型キーを省いた {} のボディは 400 になる")]
    [InlineData("Customer/GetById")]
    [InlineData("Customer/Delete")]
    public async Task BodyMissingKey_ReturnsBadRequest(string operation)
    {
        var baseUrl = _server!.BaseUrl;

        using var raw = new HttpClient();
        using var content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
        using var response = await raw.PostAsync($"{baseUrl}/quicker/{operation}", content, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var error = await response.Content.ReadFromJsonAsync<RemoteError>(Ct);
        error!.Type.Should().Be("BadRequest");
    }

    /// <summary>
    /// 19. 400 の経路ではサーバー側のログ出力も <c>OnServerError</c> フックも呼ばれない（どちらも 500 専用）
    /// </summary>
    /// <remarks>
    /// 静的カウンタは並列実行される派生スイート間で共有されるため、リクエスト単位の相関 ID ヘッダで数える。
    /// 同じ相関 ID で意図的に 500 を起こして 1 回数えられることも確認する＝「そもそも数えられていないから 0」という
    /// 空虚な検証にならないようにしている。ログ出力（<c>LogServerError</c>）はフック呼び出しと同じ catch 節の中に
    /// あるため、フックが呼ばれていないことはログも出ていないことを意味する。
    /// </remarks>
    [Fact(DisplayName = "[RemoteService] 19: 400 の経路では OnServerError フックが発火しない")]
    public async Task BadRequest_DoesNotInvokeOnServerErrorHook()
    {
        var baseUrl = _server!.BaseUrl;
        var correlationId = Guid.NewGuid().ToString();

        using var raw = new HttpClient();
        raw.DefaultRequestHeaders.Add(
            GeneratedRemoteEndpoints.CorrelationHeaderName,
            correlationId
        );

        // 必須フィールド欠落＝400。500 専用のフックは呼ばれない
        using var badContent = new StringContent(
            "{}",
            System.Text.Encoding.UTF8,
            "application/json"
        );
        using var badResponse = await raw.PostAsync(
            $"{baseUrl}/quicker/Customer/Insert",
            badContent,
            Ct
        );

        badResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        GeneratedRemoteEndpoints
            .CorrelatedHookCallCount(correlationId)
            .Should()
            .Be(0, "400 はサーバー側の失敗ではないためフックもログも呼ばれない");

        // 対照: 同じ相関 ID で 500（主キー重複）を起こすとフックは数えられる＝計測機構が生きている
        await Customers.InsertAsync(NewCustomer(1, "Alice"), Ct);
        var payload = "{\"Entity\":{\"CustomerId\":1,\"Name\":\"Alice\"}}";
        using var conflictContent = new StringContent(
            payload,
            System.Text.Encoding.UTF8,
            "application/json"
        );
        using var conflictResponse = await raw.PostAsync(
            $"{baseUrl}/quicker/Customer/Insert",
            conflictContent,
            Ct
        );

        conflictResponse.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        GeneratedRemoteEndpoints
            .CorrelatedHookCallCount(correlationId)
            .Should()
            .Be(1, "500 の経路ではフックが発火する（計測機構が機能していることの対照）");
    }

    /// <summary>
    /// 21. 名前付きクエリのページング引数（<c>take</c> / <c>skip</c>）が不正な値のリクエストは 400（BadRequest）になる
    /// </summary>
    /// <remarks>
    /// <c>take &lt;= 0</c> / <c>skip &lt; 0</c> はランタイムの <c>SqlQuery.Take</c> / <c>Skip</c> が
    /// <see cref="ArgumentOutOfRangeException"/> で拒否する値で、素通しすると「クライアントが送った値の不備」が
    /// サーバー側の未処理例外＝500（ログ＋<c>OnServerError</c> フック）に化ける。リクエスト解釈の境界で
    /// 分類する規則（必須フィールド欠落・未定義の <c>ConcurrencyMode</c> と同じ流儀）に揃える。
    /// 生成クライアントは呼び出し側の値をそのまま載せるため、素の <see cref="HttpClient"/> で直接送って観測する。
    /// 正常値（<c>take=2, skip=1</c>）が従来どおり通ることも同じ経路で対照する。
    /// </remarks>
    [Theory(
        DisplayName = "[RemoteService] 21: 不正なページング引数（take<=0 / skip<0）は 400 になる"
    )]
    [InlineData(0, 0, true)]
    [InlineData(-1, 0, true)]
    [InlineData(5, -1, true)]
    [InlineData(2, 1, false)]
    public async Task InvalidPagingArguments_ReturnBadRequest(int take, int skip, bool rejected)
    {
        await SeedAsync();

        var baseUrl = _server!.BaseUrl;

        using var raw = new HttpClient();
        using var content = new StringContent(
            $"{{\"CustomerId\":1,\"Take\":{take},\"Skip\":{skip}}}",
            System.Text.Encoding.UTF8,
            "application/json"
        );
        using var response = await raw.PostAsync(
            $"{baseUrl}/quicker/Order/GetByCustomer",
            content,
            Ct
        );

        if (rejected)
        {
            response
                .StatusCode.Should()
                .Be(HttpStatusCode.BadRequest, "ページング引数の不備はクライアント側の不備＝400");
            (await response.Content.ReadFromJsonAsync<RemoteError>(Ct))!
                .Type.Should()
                .Be("BadRequest");
        }
        else
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, "正常値は従来どおり通る");
        }
    }

    /// <summary>
    /// 22. 名前付きクエリの不正なページング引数は、直結とリモートで同型・同じパラメータ名・同じ文言の
    /// <see cref="ArgumentOutOfRangeException"/> になる（リモートは HTTP を投げる前に弾く）
    /// </summary>
    /// <remarks>
    /// <para>
    /// 直結実装は <c>Query().Skip(skip).Take(take)</c> を通るため <c>SqlQuery.Skip</c> / <c>Take</c> が
    /// <see cref="ArgumentOutOfRangeException"/> で拒否するのに対し、生成 HTTP クライアントは値をそのまま載せて
    /// サーバーの 400 へ倒していた＝実装を差し替えると catch の型が変わっていた。null 引数（実装先の一致の <c>null-argument-is-refused</c>）と同じく
    /// 「入口で直結と同じ例外」を契約とするため、型・<c>ParamName</c>・メッセージの一致まで表明する。
    /// </para>
    /// <para>
    /// <c>ParamName</c> が <c>take</c> / <c>skip</c> ではなく <c>count</c> なのは、直結が投げる例外がそうだから
    /// （<c>SqlQuery.Skip(int count)</c> / <c>Take(int count)</c> の引数名）。呼び出し側の catch フィルタが
    /// 実装の差し替えで挙動を変えないことが契約なので、直結の実際の値を写す。
    /// </para>
    /// <para>
    /// リモート側が <see cref="ArgumentOutOfRangeException"/> で失敗すること自体が「HTTP を投げていない」証拠になる
    /// （サーバーまで届いていれば 400 ＝ <c>RemoteRepositoryException</c> になる）。サーバー側の 400 分岐は
    /// 手書きクライアント向けの防御として残っており、テスト 21 が素の <see cref="HttpClient"/> で観測する。
    /// </para>
    /// </remarks>
    [Fact(
        DisplayName = "[RemoteService] 22: 不正なページング引数は直結・リモートとも ArgumentOutOfRangeException（パリティ）"
    )]
    public async Task InvalidPagingArguments_ThrowArgumentOutOfRange_LikeDirectConnection()
    {
        var services = new ServiceCollection();
        ConfigureServerRepositories(services, _db.ReadWriteCreateConnectionString);
        await using var directProvider = services.BuildServiceProvider();

        var direct = directProvider.GetRequiredService<IOrderRepository>();
        var remote = Orders;

        // take / skip の各不正値と、両方が不正なとき（直結は Skip→Take の順に検証する）の 3 ケース
        var cases = new (int Take, int Skip)[] { (0, 0), (5, -1), (0, -1) };

        foreach (var (take, skip) in cases)
        {
            var directCall = async () =>
                await direct.GetByCustomerAsync(1, take: take, skip: skip, Ct);
            var remoteCall = async () =>
                await remote.GetByCustomerAsync(1, take: take, skip: skip, Ct);

            var expected = (
                await directCall.Should().ThrowAsync<ArgumentOutOfRangeException>()
            ).Which;
            var actual = (
                await remoteCall.Should().ThrowAsync<ArgumentOutOfRangeException>()
            ).Which;

            actual
                .ParamName.Should()
                .Be(expected.ParamName, "リモートも直結と同じパラメータ名で弾く");
            actual
                .Message.Should()
                .Be(expected.Message, "文言まで一致する（どちらの検証が先に効くかも含めて同じ）");
        }

        // 正常値は従来どおり通る（対照）
        (await remote.GetByCustomerAsync(1, take: 1, skip: 0, Ct))
            .Should()
            .BeEmpty();
    }

    /// <summary>
    /// 23. 同じアプリにエンドポイントを 2 回（プレフィックス違いで）張っても、どちらの路でも CRUD と名前付きクエリが答える
    /// </summary>
    /// <remarks>
    /// 生成のエンドポイントはエンドポイント名（<c>WithName</c>）を付けない。エンドポイント名はルーティングがアプリ全体で一意を
    /// 求めるので、付けると 2 回目のマップで同じ名前が 2 つになり、最初の要求でマッチャーの構築が投げて全部の要求が 500 になる
    /// （OpenAPI の operationId は説明書の変換だけが付ける）。バイナリ転送の同じ形は
    /// <c>BinaryColumnRemoteAdoSqliteRuntimeTests</c> の 9c（同じ列の路を 2 つのグループに張る）が見る。
    /// </remarks>
    [Fact(
        DisplayName = "[RemoteService] 23: 同じアプリにプレフィックス違いで 2 回張っても、両方の路で CRUD と名前付きクエリが答える"
    )]
    public async Task MappedTwiceInOneApp_BothPrefixesAnswer()
    {
        const string secondPrefix = "/quicker-second";

        await using var server = await InProcessRemoteServer.StartAsync(
            services => ConfigureServerRepositories(services, _db.ReadWriteCreateConnectionString),
            app =>
            {
                app.MapGeneratedRemoteEndpoints(RemoteAccess.AllowAnonymous);
                app.MapGeneratedRemoteEndpoints(RemoteAccess.AllowAnonymous, prefix: secondPrefix);
            },
            Ct
        );
        await using var first = new ServiceCollection()
            .AddGeneratedHttpRemoteRepositories(server.BaseAddress(RemotePaths.DefaultPrefix))
            .BuildServiceProvider();
        await using var second = new ServiceCollection()
            .AddGeneratedHttpRemoteRepositories(server.BaseAddress(secondPrefix))
            .BuildServiceProvider();

        // 1 つ目の路で書き、2 つ目の路で読む（同じ DB を共有する）
        await first
            .GetRequiredService<ICustomerRemoteRepository>()
            .InsertAsync(NewCustomer(1, "Alice"), Ct);
        await first
            .GetRequiredService<IOrderRemoteRepository>()
            .InsertAsync(NewOrder(10, 1, 100m, "apple pie"), Ct);

        var read = await second
            .GetRequiredService<ICustomerRemoteRepository>()
            .GetByIdAsync(CustomerIdValue.Create(1), Ct);
        read!.Name.Value.Should().Be("Alice");

        (await second.GetRequiredService<IOrderRemoteRepository>().CountByCustomerAsync(1, Ct))
            .Should()
            .Be(1);
        (await first.GetRequiredService<IOrderRemoteRepository>().CountByCustomerAsync(1, Ct))
            .Should()
            .Be(1);
    }

    /// <summary>使い終えたクライアント DI・サーバー・一時 DB を破棄する</summary>
    public async ValueTask DisposeAsync()
    {
        _clientProvider?.Dispose();
        _wireClient?.Dispose();

        try
        {
            if (_server is not null)
            {
                await _wire.VerifyAsync(_server, Ct);
            }
        }
        finally
        {
            _wire.Dispose();

            if (_server is not null)
            {
                await _server.DisposeAsync();
            }

            _db.Dispose();
        }
    }
}

/// <summary>リモートサービスの e2e スイートを、サーバー実体＝QuickER の SqliteRepository で実行する派生</summary>
[RuntimeCell(RuntimeFeatures.CrudParity, RuntimeTarget.Remote, Server = RuntimeTarget.AdoSqlite)]
[RuntimeCell(RuntimeFeatures.NamedQuery, RuntimeTarget.Remote, Server = RuntimeTarget.AdoSqlite)]
[RuntimeCell(
    RuntimeFeatures.NamedQueryRawSql,
    RuntimeTarget.Remote,
    Server = RuntimeTarget.AdoSqlite
)]
public sealed class CrudParityRemoteAdoSqliteRuntimeTests : RemoteServiceRuntimeTestsBase
{
    protected override void ConfigureServerRepositories(
        IServiceCollection services,
        string connectionString
    ) => services.AddGeneratedSqliteRepositories(connectionString);
}

/// <summary>リモートサービスの e2e スイートを、サーバー実体＝EF Core Sqlite で実行する派生</summary>
[RuntimeCell(RuntimeFeatures.CrudParity, RuntimeTarget.Remote, Server = RuntimeTarget.EfCoreSqlite)]
[RuntimeCell(RuntimeFeatures.NamedQuery, RuntimeTarget.Remote, Server = RuntimeTarget.EfCoreSqlite)]
[RuntimeCell(
    RuntimeFeatures.NamedQueryRawSql,
    RuntimeTarget.Remote,
    Server = RuntimeTarget.EfCoreSqlite
)]
public sealed class CrudParityRemoteEfCoreSqliteRuntimeTests : RemoteServiceRuntimeTestsBase
{
    protected override void ConfigureServerRepositories(
        IServiceCollection services,
        string connectionString
    ) =>
        services.AddGeneratedEfCoreRepositories(options =>
            Microsoft
                .EntityFrameworkCore.SqliteDbContextOptionsBuilderExtensions.UseSqlite(
                    options,
                    connectionString
                )
                .IgnoreServiceProviderCacheLimit()
        );
}
