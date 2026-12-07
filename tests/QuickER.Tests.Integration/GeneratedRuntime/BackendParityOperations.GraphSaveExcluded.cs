using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>
/// 顧客のメモの行（グラフ保存の外の子 <c>customer_notes</c>。<paramref name="Customer"/> は論理の外部キー、
/// <paramref name="Customer"/> と <paramref name="Title"/> の組は論理の一意制約、<paramref name="Attachment"/> は除外する無制限バイナリ）
/// </summary>
public sealed record CustomerNoteRow(int Id, int Customer, string Title, byte[]? Attachment = null)
    : ParityRow
{
    public override EntityBaseCore Build() =>
        new CustomerNoteEntity
        {
            NoteId = NoteIdValue.Create(Id),
            CustomerId = CustomerIdValue.Create(Customer),
            NoteTitle = NoteTitleValue.Create(Title),
            Attachment = Attachment is null ? null : AttachmentValue.Create(Attachment),
        };
}

/// <summary>
/// メモを組み立てて指定の状態にし、スロットのグラフの顧客（<c>customers/{Customer}</c>）のメモのコレクションへ足し、
/// 同じインスタンスをスロット <paramref name="NoteSlot"/> にも置く（グラフの歩きはメモへ届かないので、メモの RowState は
/// そのスロットの根として表明する）
/// </summary>
public sealed record AddNoteOp(string Slot, string NoteSlot, CustomerNoteRow Row, RowState State)
    : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var note = (CustomerNoteEntity)Row.Build();
        NewRootOp.ApplyState(note, State);
        ((CustomerEntity)Find(backend, Slot, $"customers/{Row.Customer}")).CustomerNotes.Add(note);
        backend.Slots[NoteSlot] = note;

        return Task.FromResult("added");
    }
}

/// <summary>スロットの根に <c>MarkAdded(includeChildren: true)</c> で印を付ける</summary>
public sealed record MarkAddedWithChildrenOp(string Slot) : ParityOp
{
    public override Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        Root(backend, Slot).MarkAdded(includeChildren: true);

        return Task.FromResult("marked");
    }
}

/// <summary>
/// 名前付きクエリ <c>ListWithNotes</c>（顧客の一覧＋メモの子の一覧＝グラフ保存の外のリレーションの Include）をリモート面で
/// 呼ぶ（5 つの実装先で流れる）。戻り値は行ごとに顧客の列と、読んだメモ（キーの順）の列・親参照の有無を書く
/// </summary>
/// <remarks>
/// <paramref name="IncludeBlob"/> のときだけメモの除外 blob <c>attachment</c> を書く。EF Core は除外列も読む（docs に書いてある
/// 違い）ので、blob を書く形は基準と比べず実装先ごとの期待で表明する。リモートの 2 つの実装先は、サーバーが読んでも
/// 応答から除外列を取り除く（<c>StripExcludedFromGraph</c> はグラフ保存の外のナビゲーションも歩く）ので、未取得（null）で届く。
/// </remarks>
/// <param name="MinId">顧客の Id の下限</param>
/// <param name="IncludeBlob">メモの除外 blob を戻り値に書くか</param>
public sealed record ListWithNotesOp(int MinId, bool IncludeBlob = false) : ParityOp
{
    public override string Name => $"ListWithNotes:{(IncludeBlob ? "blob" : "columns")}";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var customers = await backend.Customers.ListWithNotesAsync(MinId, ct);

        return "rows=["
            + string.Join(
                " | ",
                customers.Select(customer =>
                    $"{ParityFormat.Customer(customer)} notes=[{Notes(customer.CustomerNotes)}]"
                )
            )
            + "]";
    }

    /// <summary>読んだメモをキーの順に、列と親参照の有無（<c>up</c>）で書く</summary>
    private string Notes(IEnumerable<CustomerNoteEntity> notes) =>
        string.Join(
            ",",
            notes
                .OrderBy(n => n.NoteId.Value)
                .Select(n =>
                    $"({ParityFormat.CustomerNote(n, IncludeBlob)} up={(n.Customer is null ? "none" : "set")})"
                )
        );
}
