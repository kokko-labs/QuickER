using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickER.Tests.GeneratedBackendParityFixture;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>木に組んだ社員を渡す保存の口</summary>
public enum TreeSave
{
    /// <summary>根（社員 1）だけを渡す単数形のグラフ保存</summary>
    Root,

    /// <summary>根だけの一覧を渡す複数形のグラフ保存</summary>
    ListOfRoot,

    /// <summary>読んだ全部の行を渡す複数形のグラフ保存</summary>
    ListOfAll,
}

/// <summary>
/// 社員を <c>GetAllAsync</c> で読み、外部キーで引いて子のナビゲーションへつないで木を組み、社員 1 から保存する。戻り値は保存した
/// 件数・行ごとの状態・行ごとの子の並び
/// </summary>
/// <remarks>
/// 自分か自分の下の行を親に持つ行は、つなぐだけで自分の下に自分と同じ実体を持つ輪になる。上司の子は <c>EmployeesByManager</c>、指導役の子は
/// <c>EmployeesByMentor</c>、後継の子は <c>EmployeeBySuccessor</c>（単一）へ入る。
/// </remarks>
/// <param name="Updated">名前を変えて Updated にする社員の Id</param>
/// <param name="Removed">Removed にする社員の Id</param>
/// <param name="Save">保存の口</param>
/// <param name="Options">保存の引数</param>
/// <param name="Descending">子を Id の大きい順につなぐか</param>
public sealed record SaveEmployeeTreeOp(
    int? Updated = null,
    int? Removed = null,
    TreeSave Save = TreeSave.Root,
    ParitySaveOptions? Options = null,
    bool Descending = false
) : ParityOp
{
    public override string Name => "SaveEmployeeTree";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var repository = backend.Remote<IEmployeeRemoteRepository>();
        var all = await EmployeeTree.ReadAsync(repository, Descending, ct);

        if (Updated is { } updated)
        {
            all[updated].EmployeeName = EmployeeNameValue.Create("edited");
            all[updated].MarkUpdated();
        }

        if (Removed is { } removed)
        {
            all[removed].MarkRemoved();
        }

        var options = (Options ?? new ParitySaveOptions()).ToSaveOptions();
        ParityHookRecorder.BeginSave(backend.Hooks);
        var saved = Save switch
        {
            TreeSave.Root => await repository.SaveAsync(all[1], options, ct),
            TreeSave.ListOfRoot => await repository.SaveAsync([all[1]], options, ct),
            _ => await repository.SaveAsync(all.Values.ToList(), options, ct),
        };

        return $"saved={backend.Record(saved)} {EmployeeTree.Format(all.Values)}";
    }
}

/// <summary>
/// 社員を木に組み、社員 1 に <c>MarkAdded(includeChildren: true)</c> を呼ぶ（保存しない）。戻り値は行ごとの状態と子の並び
/// </summary>
public sealed record MarkEmployeeTreeAddedOp : ParityOp
{
    public override string Name => "MarkEmployeeTreeAdded";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var all = await EmployeeTree.ReadAsync(
            backend.Remote<IEmployeeRemoteRepository>(),
            descending: false,
            ct
        );
        all[1].MarkAdded(includeChildren: true);

        return EmployeeTree.Format(all.Values);
    }
}

/// <summary>社員の一覧から組む木</summary>
internal static class EmployeeTree
{
    /// <summary>全部の社員を読み、外部キーで引いて親の子のナビゲーションへ入れる</summary>
    public static async Task<SortedDictionary<int, EmployeeEntity>> ReadAsync(
        IEmployeeRemoteRepository repository,
        bool descending,
        CancellationToken ct
    )
    {
        var all = new SortedDictionary<int, EmployeeEntity>(
            (await repository.GetAllAsync(ct)).ToDictionary(e => e.Id.Value)
        );

        foreach (var employee in descending ? all.Values.Reverse() : all.Values)
        {
            if (employee.ManagerId is { } manager)
            {
                all[manager.Value].EmployeesByManager.Add(employee);
            }

            if (employee.MentorId is { } mentor)
            {
                all[mentor.Value].EmployeesByMentor.Add(employee);
            }

            if (employee.SuccessorId is { } successor)
            {
                all[successor.Value].EmployeeBySuccessor = employee;
            }
        }

        return all;
    }

    /// <summary>行ごとの <c>Id:状態[上司の子/指導役の子/後継の子]</c></summary>
    public static string Format(IEnumerable<EmployeeEntity> rows) =>
        string.Join(
            " ",
            rows.Select(e =>
                $"{e.Id.Value}:{e.RowState}[{Ids(e.EmployeesByManager)}/{Ids(e.EmployeesByMentor)}/"
                + $"{e.EmployeeBySuccessor?.Id.Value}]"
            )
        );

    private static string Ids(IEnumerable<EmployeeEntity> rows) =>
        string.Join(",", rows.Select(e => e.Id.Value));
}

/// <summary>
/// 輪（自分を拠点に持つ <c>anchors/1</c>）を下に持つ <c>anchor_codes/C1</c> の代替キー <c>code_tag</c> を変え、<c>anchor_codes/C2</c>
/// と一緒に保存する。戻り値は保存した件数と、保存先の <c>anchor_codes</c> の行
/// </summary>
/// <param name="TakesDeletedTag">
/// true なら C2 を削除して C1 がその値を取る（削除の後へ回す行の下に輪がある形）。false なら C1 が手放した値を C2 が取る（保存の順を
/// 入れ替える形で、輪は入れ替えを求める行の下にある）
/// </param>
public sealed record SaveTagAboveRingOp(bool TakesDeletedTag) : ParityOp
{
    public override string Name => "SaveTagAboveRing";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var repository = backend.Remote<IAnchorCodeRemoteRepository>();
        var first = await ReadAsync(repository, "C1", ct);
        var second = await ReadAsync(repository, "C2", ct);
        var ring =
            await backend
                .Remote<IAnchorRemoteRepository>()
                .GetByIdAsync(AnchorIdValue.Create(1), ct)
            ?? throw new InvalidOperationException("anchors/1 is missing.");
        ring.AnchorsByHomeCodeAnchor.Add(ring);
        first.AnchorsByBaseCodeAnchorCode.Add(ring);

        first.CodeTag = CodeTagValue.Create(TakesDeletedTag ? "C2" : "C9");
        first.MarkUpdated();

        if (TakesDeletedTag)
        {
            second.MarkRemoved();
        }
        else
        {
            second.CodeTag = CodeTagValue.Create("C1");
            second.MarkUpdated();
        }

        ParityHookRecorder.BeginSave(backend.Hooks);
        var saved = backend.Record(
            await repository.SaveAsync([second, first], SaveOptions.Default, ct)
        );
        var rows = (await backend.Outside.AnchorCodes.GetAllAsync(ct))
            .OrderBy(c => c.AnchorCode.Value, StringComparer.Ordinal)
            .Select(c => $"{c.AnchorCode.Value}:{c.CodeTag.Value}");

        return $"saved={saved} {string.Join(" ", rows)}";
    }

    private static async Task<AnchorCodeEntity> ReadAsync(
        IAnchorCodeRemoteRepository repository,
        string code,
        CancellationToken ct
    ) =>
        await repository.GetByIdAsync(AnchorCodeValue.Create(code), ct)
        ?? throw new InvalidOperationException($"anchor_codes/{code} is missing.");
}

/// <summary>
/// 変更の無い社員 3 を、名前を変えた社員 1 の部下と、削除する社員 2 の弟子の両方に置いて、1 と 2 を一緒に保存する。戻り値は保存した件数と、
/// 社員ごとの「保存が残した」の印（<c>+</c> は残した・<c>-</c> は印なし）
/// </summary>
/// <param name="CascadeDelete">削除を下の行へ及ぼすか</param>
public sealed record SaveRowSharedWithDeletedOp(bool CascadeDelete) : ParityOp
{
    public override string Name => "SaveRowSharedWithDeleted";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var repository = backend.Remote<IEmployeeRemoteRepository>();
        var rows = await EmployeeTree.ReadAsync(repository, descending: false, ct);
        rows[1].EmployeeName = EmployeeNameValue.Create("edited");
        rows[1].MarkUpdated();
        rows[3].MentorId = rows[2].Id;
        rows[2].EmployeesByMentor.Add(rows[3]);
        rows[2].MarkRemoved();

        ParityHookRecorder.BeginSave(backend.Hooks);
        var saved = backend.Record(
            await repository.SaveAsync(
                [rows[1], rows[2]],
                new SaveOptions { CascadeDelete = CascadeDelete },
                ct
            )
        );

        return $"saved={saved} {string.Join(" ", rows.Values.Select(e => $"{e.Id.Value}{e.IsKeptBySave switch { true => "+", false => "-", null => "?" }}"))}";
    }
}

/// <summary>
/// 輪（自分を指導役に持つ社員 2）を下に持つ社員 1 が、同じ保存で削除する社員 3 の後継（一意だが代替キーではない列）を取る。
/// 戻り値は保存した件数と、保存先の社員ごとの後継
/// </summary>
public sealed record SaveSuccessorAboveRingOp : ParityOp
{
    public override string Name => "SaveSuccessorAboveRing";

    public override async Task<string> RunAsync(ParityBackend backend, CancellationToken ct)
    {
        var repository = backend.Remote<IEmployeeRemoteRepository>();
        var rows = await EmployeeTree.ReadAsync(repository, descending: false, ct);
        rows[1].SuccessorId = rows[3].SuccessorId;
        rows[1].MarkUpdated();
        rows[3].MarkRemoved();

        ParityHookRecorder.BeginSave(backend.Hooks);
        var saved = backend.Record(
            await repository.SaveAsync([rows[3], rows[1]], SaveOptions.Default, ct)
        );
        var stored = (await repository.GetAllAsync(ct))
            .OrderBy(e => e.Id.Value)
            .Select(e => $"{e.Id.Value}:{e.SuccessorId?.Value}");

        return $"saved={saved} {string.Join(" ", stored)}";
    }
}
