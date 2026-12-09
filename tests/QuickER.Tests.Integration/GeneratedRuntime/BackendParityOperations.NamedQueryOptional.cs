using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 省略できるパラメータを持つ名前付きクエリ <c>ListOptional</c>（BackendParityFixtureDefinition）をリモート面のリポジトリで呼ぶ
/// （5 つの実装先で流れる）。戻り値は行ごとに、根の列と読んだ親の列（<see cref="NamedQueryIncludeOp"/> と同じ書式）
/// </summary>
/// <remarks>
/// <para>
/// クエリの条件は <c>order_id &gt;= @minId AND customer_id IN @customerIds AND amount &gt;= @minAmount AND memo = @memo</c>
/// （注文の Id の順・ページング・顧客の親参照の Include）。<c>minId</c> は印なし、<c>customerIds</c>（素の int のリスト）と
/// <c>minAmount</c> は null なら外す、<c>memo</c> は null か空文字列なら外す。
/// </para>
/// <para>
/// <see cref="OmitNullsOnWire"/> が真のとき、リモートの 2 つの実装先は生成クライアントを通さず、null の引数のプロパティを
/// 書かない本文を送る（引数の省略）。直結の 3 つの実装先は同じ値をそのまま渡すので、省略が null と同じに読まれることを
/// 5 つの実装先の一致で確かめる。
/// </para>
/// </remarks>
/// <param name="MinId">注文の Id の下限（印なし）</param>
/// <param name="CustomerIds">顧客の Id のリスト（null なら外す）</param>
/// <param name="MinAmount">金額の下限（null なら外す）</param>
/// <param name="Memo">メモ（null か空文字列なら外す）</param>
/// <param name="OmitNullsOnWire">リモートで null の引数を本文から省くか</param>
public sealed record NamedQueryOptionalOp(
    int MinId,
    int[]? CustomerIds,
    decimal? MinAmount,
    string? Memo,
    bool OmitNullsOnWire = false
) : ParityOp
{
    public override string Name =>
        OmitNullsOnWire ? "NamedQueryOptional:Omitted" : "NamedQueryOptional";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var rows =
            OmitNullsOnWire && ParityBackendKinds.IsRemote(backend.Kind)
                ? await PostOmittingNullsAsync(backend, ct)
                : await backend.Orders.ListOptionalAsync(
                    MinId,
                    CustomerIds,
                    MinAmount,
                    Memo,
                    100,
                    0,
                    ct
                );

        return NamedQueryIncludeOp.Rows(
            rows,
            order =>
                $"{ParityFormat.Order(order, includeBlobs: false)} "
                + NamedQueryIncludeOp.Parent("parent", order.Customer, c => c.Orders.Count)
        );
    }

    /// <summary>null の引数のプロパティを書かない本文で送り、応答を生成クライアントと同じ設定で読む</summary>
    private async Task<IReadOnlyList<OrderEntity>> PostOmittingNullsAsync(
        ParityBackend backend,
        CancellationToken ct
    )
    {
        var body = new JsonObject
        {
            ["MinId"] = MinId,
            ["Take"] = 100,
            ["Skip"] = 0,
        };

        if (CustomerIds is not null)
        {
            body["CustomerIds"] = new JsonArray([.. CustomerIds.Select(id => (JsonNode)id)]);
        }

        if (MinAmount is not null)
        {
            body["MinAmount"] = MinAmount.Value;
        }

        if (Memo is not null)
        {
            body["Memo"] = Memo;
        }

        var json = await backend.PostRemoteOperationAsync(
            "Order",
            "ListOptional",
            body.ToJsonString(),
            ct
        );

        return JsonSerializer.Deserialize<List<OrderEntity>>(json, RemoteJson.WithParentReferences)
            ?? [];
    }
}

/// <summary>
/// 省略できるパラメータを OR 群の選択肢に持つ名前付きクエリ <c>ListAnyOf</c>（BackendParityFixtureDefinition）をリモート面の
/// リポジトリで呼ぶ（5 つの実装先で流れる）。戻り値は行ごとの根の列
/// </summary>
/// <remarks>
/// <para>
/// クエリの条件は <c>order_id &gt;= @minId AND (customer_id IN @customerIds OR amount &gt;= @minAmount OR memo = @memo)
/// AND (order_id = @pick OR customer_id = @pick)</c>（注文の Id の順・ページング）。<c>minId</c> は印なし、<c>customerIds</c>・
/// <c>minAmount</c>・<c>pick</c> は null なら外す、<c>memo</c> は null か空文字列なら外す。1 つ目の群は選択肢ごとに違う
/// パラメータ（外れた選択肢だけを外し、全部外れたら項ごと外す）、2 つ目の群はどの選択肢も同じパラメータ。
/// </para>
/// <para>
/// <see cref="OmitNullsOnWire"/> の意味は <see cref="NamedQueryOptionalOp"/> と同じ（リモートで null の引数のプロパティを省く）。
/// </para>
/// </remarks>
/// <param name="MinId">注文の Id の下限（印なし）</param>
/// <param name="CustomerIds">顧客の Id のリスト（null なら外す）</param>
/// <param name="MinAmount">金額の下限（null なら外す）</param>
/// <param name="Memo">メモ（null か空文字列なら外す）</param>
/// <param name="Pick">注文の Id か顧客の Id（null なら外す）</param>
/// <param name="OmitNullsOnWire">リモートで null の引数を本文から省くか</param>
public sealed record NamedQueryAnyOfOp(
    int MinId,
    int[]? CustomerIds,
    decimal? MinAmount,
    string? Memo,
    int? Pick,
    bool OmitNullsOnWire = false
) : ParityOp
{
    public override string Name => OmitNullsOnWire ? "NamedQueryAnyOf:Omitted" : "NamedQueryAnyOf";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var rows =
            OmitNullsOnWire && ParityBackendKinds.IsRemote(backend.Kind)
                ? await PostOmittingNullsAsync(backend, ct)
                : await backend.Orders.ListAnyOfAsync(
                    MinId,
                    CustomerIds,
                    MinAmount,
                    Memo,
                    Pick,
                    100,
                    0,
                    ct
                );

        return NamedQueryIncludeOp.Rows(
            rows,
            order => ParityFormat.Order(order, includeBlobs: false)
        );
    }

    /// <summary>null の引数のプロパティを書かない本文で送り、応答を生成クライアントと同じ設定で読む</summary>
    private async Task<IReadOnlyList<OrderEntity>> PostOmittingNullsAsync(
        ParityBackend backend,
        CancellationToken ct
    )
    {
        var body = new JsonObject
        {
            ["MinId"] = MinId,
            ["Take"] = 100,
            ["Skip"] = 0,
        };

        if (CustomerIds is not null)
        {
            body["CustomerIds"] = new JsonArray([.. CustomerIds.Select(id => (JsonNode)id)]);
        }

        if (MinAmount is not null)
        {
            body["MinAmount"] = MinAmount.Value;
        }

        if (Memo is not null)
        {
            body["Memo"] = Memo;
        }

        if (Pick is not null)
        {
            body["Pick"] = Pick.Value;
        }

        var json = await backend.PostRemoteOperationAsync(
            "Order",
            "ListAnyOf",
            body.ToJsonString(),
            ct
        );

        return JsonSerializer.Deserialize<List<OrderEntity>>(json, RemoteJson.Options) ?? [];
    }
}
