using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// Save フックの After が、手の頼んだキー（<c>object</c>）で context の <c>WriteBinaryColumnAsync</c> を呼ぶ受け渡し。頼みが無ければ
/// 何もしない
/// </summary>
/// <remarks>
/// 鍵は実装先の記録の並び（<see cref="ParityBackend.Hooks"/>。リモートのサーバーのフックも同じ並びへ書く）。実装先の組み立ての条件に
/// 足さないのは、条件が乱数の列の種の指紋の要約に入るため。
/// </remarks>
internal static class ParityHookKeyWrites
{
    /// <summary>頼みと、その答え</summary>
    private sealed class Request(object key, string? property)
    {
        /// <summary>渡すキー</summary>
        public object Key { get; } = key;

        /// <summary>書く先のプロパティ（null は、その表の書ける blob）</summary>
        public string? Property { get; } = property;

        /// <summary>書き込みの答え（フックがまだ呼ばれていなければ <c>not-called</c>）</summary>
        public string Answer { get; set; } = "not-called";
    }

    private static readonly ConditionalWeakTable<List<string>, Request> Requests = new();

    /// <summary>次の保存の After に、このキー（と、名指しすればそのプロパティ）で書くことを頼む</summary>
    public static void Ask(List<string> log, object key, string? property = null) =>
        Requests.AddOrUpdate(log, new Request(key, property));

    /// <summary>頼みを取り下げ、答えを返す</summary>
    public static string TakeAnswer(List<string> log)
    {
        var answer = Requests.TryGetValue(log, out var request) ? request.Answer : "not-asked";
        Requests.Remove(log);

        return answer;
    }

    /// <summary>
    /// 頼みがあれば <see cref="ParityHookRecorder.HookPayload"/> を書き、戻り値か例外の型を答えに残す（例外は飲み込む＝保存は続ける。
    /// 断ったときに保存先の blob が変わらないことを、同じ保存の後の行で見るため）
    /// </summary>
    public static async Task RunAsync(
        List<string> log,
        Func<string?, object, Stream, Task<bool>> write
    )
    {
        if (!Requests.TryGetValue(log, out var request))
        {
            return;
        }

        using var source = new MemoryStream(ParityHookRecorder.HookPayload);

        try
        {
            request.Answer = (await write(request.Property, request.Key, source)).ToString();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            request.Answer = exception is ArgumentException argument
                ? $"throws {exception.GetType().Name} param={argument.ParamName}"
                : $"throws {exception.GetType().Name}";
        }
    }
}

/// <summary>キーの型の違いを見る表</summary>
public enum ParityKeyColumn
{
    /// <summary><c>folder_items.folder_item_id</c>（bigint）。書く先は <c>scan</c></summary>
    BigInt,

    /// <summary><c>orders.order_id</c>（int）。書く先は <c>payload</c></summary>
    Int,
}

/// <summary>
/// 行を読んで変更し、Save フックの After に <paramref name="Key"/> をキーとして除外 blob を書かせる。戻り値は、書き込みの答え
/// </summary>
/// <param name="Column">キーの列</param>
/// <param name="Row">保存する行のキー</param>
/// <param name="Key">フックが <c>WriteBinaryColumnAsync</c> へ渡すキー</param>
public sealed record HookKeyWriteOp(ParityKeyColumn Column, int Row, object Key) : ParityOp
{
    public override string Name => $"HookKeyWrite:{Column}:{Key.GetType().Name}";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        ParityHookKeyWrites.Ask(backend.Hooks, Key);
        ParityHookRecorder.BeginSave(backend.Hooks);

        if (Column == ParityKeyColumn.BigInt)
        {
            var items = backend.Remote<IFolderItemRemoteRepository>();
            var item =
                await items.GetByIdAsync(FolderItemIdValue.Create(Row), ct)
                ?? throw new InvalidOperationException($"folder_items/{Row} is missing.");
            item.ItemCaption = ItemCaptionValue.Create("hooked");
            item.MarkUpdated();
            backend.Record(await items.SaveAsync(item, SaveOptions.Default, ct));
        }
        else
        {
            var order =
                await backend.Orders.GetByIdAsync(OrderIdValue.Create(Row), ct)
                ?? throw new InvalidOperationException($"orders/{Row} is missing.");
            order.Memo = MemoValue.Create("hooked");
            order.MarkUpdated();
            backend.Record(await backend.Orders.SaveAsync(order, SaveOptions.Default, ct));
        }

        return $"write={ParityHookKeyWrites.TakeAnswer(backend.Hooks)}";
    }
}
