using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>フォルダーの中身の行が値を持つ、除外 blob の列</summary>
public enum ParityHeldBinary
{
    /// <summary>計算列 <c>scan_digest</c>（値は DB が作る）</summary>
    Computed,

    /// <summary>利用者が書く列 <c>scan</c>（対照）</summary>
    Written,
}

/// <summary>除外 blob に値を持つ行を更新する入口</summary>
public enum ParityHeldBinaryEntry
{
    /// <summary>1 行の更新</summary>
    Update,

    /// <summary>1 つの根のグラフ保存</summary>
    Save,

    /// <summary>複数の根のグラフ保存</summary>
    SaveMany,

    /// <summary>親のグラフ保存の、子の行</summary>
    SaveChild,

    /// <summary>グラフ保存の After がほかの列を変える（保存がもう 1 度 UPDATE を流す）</summary>
    SaveEditedByAfter,

    /// <summary>1 行の更新の要求を、生成クライアントを通さずに送る</summary>
    WireUpdate,

    /// <summary>グラフ保存の要求を、生成クライアントを通さずに送る</summary>
    WireSave,
}

/// <summary>Save フックの After が、手の頼みがあるときだけフォルダーの中身の <c>item_caption</c> を変える受け渡し</summary>
/// <remarks>鍵を実装先の記録の並びにする理由は <see cref="ParityHookKeyWrites"/> と同じ。</remarks>
internal static class ParityHookCaptionEdits
{
    /// <summary>After が入れる値</summary>
    public const string Caption = "after";

    private static readonly ConditionalWeakTable<List<string>, object> Requests = new();

    /// <summary>次の保存の After に頼む</summary>
    public static void Ask(List<string> log) => Requests.AddOrUpdate(log, log);

    /// <summary>頼みがあれば取り下げて true を返す</summary>
    public static bool Take(List<string> log) => Requests.Remove(log);
}

/// <summary>
/// フォルダーの中身の行 <paramref name="Id"/> を読み、<paramref name="Column"/> に保存先と違う値を持たせたまま <c>item_caption</c> を変えて
/// 更新する（<c>WithUnboundedBinary</c> で読んだ行の更新と同じ形。値を違えるのは、書かれたことを見分けるため）。戻り値は、書けたか、
/// 例外の型
/// </summary>
/// <param name="Id">行のキー</param>
/// <param name="Column">値を持つ列</param>
/// <param name="Entry">更新の入口</param>
public sealed record UpdateHoldingBinaryOp(
    int Id,
    ParityHeldBinary Column,
    ParityHeldBinaryEntry Entry
) : ParityOp
{
    /// <summary>行に持たせる値</summary>
    public static readonly byte[] Held = [0x99, 0x98];

    /// <summary>通信の無い実装先での、送る入口の戻り値（何もしない）</summary>
    public const string NoWire = "no-wire";

    /// <summary>要求を直に送る入口か</summary>
    public static bool IsWire(ParityHeldBinaryEntry entry) =>
        entry is ParityHeldBinaryEntry.WireUpdate or ParityHeldBinaryEntry.WireSave;

    public override string Name => $"UpdateHoldingBinary:{Column}:{Entry}";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        if (IsWire(Entry) && !ParityBackendKinds.IsRemote(backend.Kind))
        {
            return NoWire;
        }

        var items = backend.Remote<IFolderItemRemoteRepository>();
        var item =
            await items.GetByIdAsync(FolderItemIdValue.Create(Id), ct)
            ?? throw new InvalidOperationException($"folder_items/{Id} is missing.");

        if (Column == ParityHeldBinary.Computed)
        {
            item.ScanDigest = ScanDigestValue.Create(Held);
        }
        else
        {
            item.Scan = ScanValue.Create(Held);
        }

        item.ItemCaption = ItemCaptionValue.Create("edited");
        item.MarkUpdated();
        ParityHookRecorder.BeginSave(backend.Hooks);

        switch (Entry)
        {
            case ParityHeldBinaryEntry.Update:
                return $"written={await items.UpdateAsync(item, cancellationToken: ct)}";
            case ParityHeldBinaryEntry.SaveEditedByAfter:
                ParityHookCaptionEdits.Ask(backend.Hooks);
                backend.Record(await items.SaveAsync(item, SaveOptions.Default, ct));

                return $"written={!ParityHookCaptionEdits.Take(backend.Hooks)}";
            case ParityHeldBinaryEntry.Save:
                backend.Record(await items.SaveAsync(item, SaveOptions.Default, ct));

                return "written=True";
            case ParityHeldBinaryEntry.SaveMany:
                backend.Record(
                    await items.SaveAsync(new List<FolderItemEntity> { item }, null, ct)
                );

                return "written=True";
            case ParityHeldBinaryEntry.SaveChild:
                var folders = backend.Remote<IFolderRemoteRepository>();
                var folder =
                    await folders.GetByIdAsync(FolderIdValue.Create(1), ct)
                    ?? throw new InvalidOperationException("folders/1 is missing.");
                folder.FolderItemsByLabelFolder.Add(item);
                backend.Record(await folders.SaveAsync(folder, SaveOptions.Default, ct));

                return "written=True";
            default:
                return await PostAsync(backend, item, ct);
        }
    }

    private async Task<string> PostAsync(
        ParityBackend backend,
        FolderItemEntity item,
        CancellationToken ct
    )
    {
        var (operation, body) =
            Entry == ParityHeldBinaryEntry.WireUpdate
                ? ("Update", (object)new RemoteUpdateRequest<FolderItemEntity>(item))
                : ("Save", new RemoteSaveRequest<FolderItemEntity>(item, true, true, false));

        try
        {
            await backend.PostRemoteOperationAsync(
                "FolderItem",
                operation,
                JsonSerializer.Serialize(body, body.GetType(), RemoteJson.Options),
                ct
            );

            return "written=True";
        }
        catch (HttpRequestException ex) when (ex.StatusCode is { } status)
        {
            return $"status={(int)status}";
        }
    }
}

/// <summary>計算列の blob の口：Stream で読むか、サーバーの列の路へ書き込みの要求を送るか、Save フックから書く</summary>
/// <param name="Id">行のキー</param>
/// <param name="Verb">
/// <c>READ</c>（生成した <c>ReadScanDigestAsync</c>）・<c>HOOK</c>（After の <c>WriteBinaryColumnAsync</c>）か、送る要求の動詞
/// （<c>PUT</c>・<c>DELETE</c>）
/// </param>
public sealed record ComputedBinaryEndpointOp(int Id, string Verb) : ParityOp
{
    public override string Name => $"ComputedBinaryEndpoint:{Verb}";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        if (Verb == "READ")
        {
            using var destination = new MemoryStream();
            var found = await backend
                .Remote<IFolderItemRemoteRepository>()
                .ReadScanDigestAsync(FolderItemIdValue.Create(Id), destination, ct);

            return $"found={found} bytes={Convert.ToHexString(destination.ToArray())}";
        }

        if (Verb == "HOOK")
        {
            ParityHookKeyWrites.Ask(
                backend.Hooks,
                FolderItemIdValue.Create(Id),
                nameof(FolderItemEntity.ScanDigest)
            );
            ParityHookRecorder.BeginSave(backend.Hooks);
            var items = backend.Remote<IFolderItemRemoteRepository>();
            var item =
                await items.GetByIdAsync(FolderItemIdValue.Create(Id), ct)
                ?? throw new InvalidOperationException($"folder_items/{Id} is missing.");
            item.ItemCaption = ItemCaptionValue.Create("hooked");
            item.MarkUpdated();
            backend.Record(await items.SaveAsync(item, SaveOptions.Default, ct));

            return $"write={ParityHookKeyWrites.TakeAnswer(backend.Hooks)}";
        }

        return ParityBackendKinds.IsRemote(backend.Kind)
            ? $"status={await backend.SendBinaryColumnAsync("FolderItem", "ScanDigest", Id, new(Verb), ct)}"
            : UpdateHoldingBinaryOp.NoWire;
    }
}
