using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using QuickER.Tests.GeneratedConcurrencyFixture;
using Xunit;

namespace QuickER.Tests.Integration.GeneratedRuntime;

/// <summary>囲みの中で流す書き込み（手を入れる行はメモ 10。直接の書き込みはメモだけを書く）</summary>
public enum RestoredWrite
{
    /// <summary>新しい親とメモのグラフ保存（メモの外部キーは保存が埋める）</summary>
    Add,

    /// <summary>親とメモを更新するグラフ保存</summary>
    Update,

    /// <summary>囲みの外で 1 度保存した親とメモを、もう一度更新するグラフ保存</summary>
    UpdateSavedRows,

    /// <summary>3 つのメモの真ん中だけを消すグラフ保存</summary>
    RemoveChild,

    /// <summary>新しい親とメモを保存し、直してもう一度保存する</summary>
    AddThenUpdate,

    /// <summary>直接の <c>InsertAsync</c></summary>
    DirectInsert,

    /// <summary>直接の <c>UpdateAsync</c></summary>
    DirectUpdate,
}

/// <summary>書き込みの後、囲みを閉じる前に、利用者がメモか親のコレクションへ入れる手</summary>
public enum RestoredHand
{
    /// <summary>何もしない</summary>
    None,

    /// <summary>値を変える（印は付けない）</summary>
    Edit,

    /// <summary>更新の印を付ける</summary>
    MarkUpdated,

    /// <summary>削除の印を付ける</summary>
    MarkRemoved,

    /// <summary>新しい行の印を付ける</summary>
    MarkAdded,

    /// <summary>印を外す</summary>
    MarkUnchanged,

    /// <summary>主キーを変えて、新しい行の印を付ける</summary>
    RekeyAndMarkAdded,

    /// <summary>親のコレクションを、空の別のコレクションへ差し替える</summary>
    ReplaceCollection,

    /// <summary>親のコレクションを空にする</summary>
    ClearCollection,

    /// <summary>メモを親のコレクションの先頭へ入れ直す</summary>
    PutBack,

    /// <summary>メモの、保存が書いたか消したかの印を外す（画面用のモデルからの組み立て直しがする）</summary>
    ClearKeptMark,

    /// <summary>メモの版を別の値に変える</summary>
    ChangeVersion,
}

/// <summary>囲みを閉じた後に、最初に読むもの</summary>
public enum RestoredFirstRead
{
    /// <summary>メモの状態</summary>
    State,

    /// <summary>メモの、保存が書いたか消したかの印</summary>
    KeptMark,

    /// <summary>親の下の行</summary>
    Children,

    /// <summary>何も読まずに、もう一度保存する</summary>
    Save,

    /// <summary>メモの版の列（保存が入れた値のまま見える）</summary>
    Version,

    /// <summary>メモの外部キーの列（保存が埋めた値のまま見える）</summary>
    ForeignKey,

    /// <summary>親のコレクションのプロパティ（保存が外した行は抜けたまま見える）</summary>
    Collection,

    /// <summary>版の列を読んでから、もう一度保存する</summary>
    VersionThenSave,

    /// <summary>コレクションのプロパティを読んでから、もう一度保存する</summary>
    CollectionThenSave,

    /// <summary>JSON</summary>
    Json,

    /// <summary>複製</summary>
    Clone,

    /// <summary>囲みを閉じる前に写した行と、列の値が同じか</summary>
    SameValues,

    /// <summary>囲みを閉じる前に写した行から見て、列の値が同じか</summary>
    SameValuesAsOther,

    /// <summary>列の値のハッシュ</summary>
    ValueHash,

    /// <summary>画面用のモデル</summary>
    EditModel,
}

/// <summary>囲みの中の書き込み・手・最初に読むものの 1 組</summary>
/// <param name="Write">書き込み</param>
/// <param name="Hand">手</param>
/// <param name="First">最初に読むもの</param>
public sealed record RestoredCase(RestoredWrite Write, RestoredHand Hand, RestoredFirstRead First)
{
    /// <summary>メモだけを直接書くか</summary>
    public bool IsDirect => Write is RestoredWrite.DirectInsert or RestoredWrite.DirectUpdate;

    /// <summary>流す組</summary>
    public static IReadOnlyList<RestoredCase> All { get; } =
    [
        .. from write in Enum.GetValues<RestoredWrite>()
        from hand in Enum.GetValues<RestoredHand>()
        from first in Enum.GetValues<RestoredFirstRead>()
        let restoredCase = new RestoredCase(write, hand, first)
        // 直接の書き込みには親が無く、もう一度流す形は外のトランザクションの組が受け持つ
        where
            !restoredCase.IsDirect
            || (
                hand
                    is not (
                        RestoredHand.ReplaceCollection
                        or RestoredHand.ClearCollection
                        or RestoredHand.PutBack
                    )
                && first
                    is not (
                        RestoredFirstRead.Children
                        or RestoredFirstRead.Save
                        or RestoredFirstRead.Collection
                        or RestoredFirstRead.VersionThenSave
                        or RestoredFirstRead.CollectionThenSave
                    )
            )
        select restoredCase,
    ];

    /// <summary>囲みを閉じた後に、もう一度保存するか</summary>
    public bool SavesAgain =>
        First
            is RestoredFirstRead.Save
                or RestoredFirstRead.VersionThenSave
                or RestoredFirstRead.CollectionThenSave;

    /// <summary>囲みの中で新しく書いた行か</summary>
    public bool IsNew =>
        Write is RestoredWrite.Add or RestoredWrite.AddThenUpdate or RestoredWrite.DirectInsert;

    /// <summary>囲みを閉じた後に、行の状態より先に読んだメモの版（囲みが巻き戻っても、閉じる前の値のまま）</summary>
    public string UnresolvedVersion =>
        Write == RestoredWrite.RemoveChild && Hand != RestoredHand.ChangeVersion ? "前" : "後";

    /// <summary>囲みを閉じた後に、行の状態より先に読んだメモの外部キー（囲みが巻き戻っても、保存が埋めた値のまま）</summary>
    public string UnresolvedForeignKey =>
        Write is RestoredWrite.Add or RestoredWrite.AddThenUpdate ? "3" : "1";

    /// <summary>囲みを閉じた後に、プロパティから先に読んだコレクションのメモ（囲みが巻き戻っても、保存が外したメモは抜けたまま）</summary>
    public IReadOnlyList<int> UnresolvedChildren =>
        Write == RestoredWrite.RemoveChild && Hand != RestoredHand.PutBack
            ? [.. RestoredChildren.Where(id => id is 11 or 12)]
            : RestoredChildren;

    /// <summary>先に読んだ版を別の実体へ移した更新の答えと、ほかの利用者がそのメモを更新した後の、同じ更新の答え</summary>
    /// <remarks>古い版は、どちらの更新でも競合になり、ほかの利用者の変更を上書きしない。</remarks>
    public (string First, string AfterOther) StaleVersionOutcomes(OuterTransaction outer)
    {
        const string modified = "throws SaveConflictException Modified";
        // 直接の UpdateAsync は、行が無いと例外を投げずに false を返す
        const string notFound = "False";
        var isStored =
            outer == OuterTransaction.Completed ? Write != RestoredWrite.RemoveChild : !IsNew;

        if (!isStored)
        {
            return (notFound, notFound);
        }

        var isCurrent =
            Hand != RestoredHand.ChangeVersion
            && (outer == OuterTransaction.Completed || Write == RestoredWrite.RemoveChild);
        return (isCurrent ? "True" : modified, modified);
    }

    /// <summary>手を入れた後のメモの状態</summary>
    private RowState StateAfterHand =>
        Hand switch
        {
            // 更新の印は、変更の無い行にだけ付く
            RestoredHand.MarkUpdated => Write == RestoredWrite.RemoveChild
                ? RowState.Removed
                : RowState.Updated,
            RestoredHand.MarkRemoved => RowState.Removed,
            RestoredHand.MarkAdded or RestoredHand.RekeyAndMarkAdded => RowState.Added,
            RestoredHand.MarkUnchanged => RowState.Unchanged,
            _ => Write == RestoredWrite.RemoveChild ? RowState.Removed : RowState.Unchanged,
        };

    /// <summary>囲みが巻き戻った後のメモの状態</summary>
    /// <remarks>
    /// 行は囲みの前の DB に戻る。新しい行は無いので新しい行へ、保存済みの行はあるので、書いた変更をもう一度送る更新へ戻す。
    /// 保存の後に付けた印は、行のあるなしと食い違わない限り残す。
    /// </remarks>
    public RowState RestoredState =>
        (Write, StateAfterHand) switch
        {
            (
                RestoredWrite.Add
                    or RestoredWrite.AddThenUpdate,
                RowState.Unchanged
                    or RowState.Updated
            ) => RowState.Added,
            (RestoredWrite.Update or RestoredWrite.UpdateSavedRows, RowState.Unchanged) =>
                RowState.Updated,
            (RestoredWrite.RemoveChild, RowState.Added)
                when Hand != RestoredHand.RekeyAndMarkAdded => RowState.Updated,
            _ => StateAfterHand,
        };

    /// <summary>囲みが巻き戻った後の親の状態</summary>
    public RowState RestoredRootState =>
        Write switch
        {
            RestoredWrite.Add or RestoredWrite.AddThenUpdate => RowState.Added,
            RestoredWrite.Update or RestoredWrite.UpdateSavedRows => RowState.Updated,
            _ => RowState.Unchanged,
        };

    /// <summary>囲みが巻き戻った後の親の、保存が書いたか消したかの印</summary>
    public string RestoredRootMark => Write == RestoredWrite.UpdateSavedRows ? "True" : "-";

    /// <summary>囲みが巻き戻った後のメモの、保存が書いたか消したかの印（利用者が外した印は戻さない）</summary>
    public string RestoredMark => Hand == RestoredHand.ClearKeptMark ? "-" : RestoredRootMark;

    /// <summary>囲みが巻き戻った後の、親の下のメモ（並びつき。主キーを変えたメモは 77）</summary>
    public IReadOnlyList<int> RestoredChildren
    {
        get
        {
            var note = Hand == RestoredHand.RekeyAndMarkAdded ? 77 : 10;
            var isRemoved = Write == RestoredWrite.RemoveChild;
            return Hand switch
            {
                RestoredHand.ReplaceCollection => [],
                // 空にしたのは利用者。戻すのは、保存が外したメモだけ
                RestoredHand.ClearCollection => isRemoved ? [note] : [],
                RestoredHand.PutBack => isRemoved ? [note, 11, 12] : [note],
                _ => isRemoved ? [11, note, 12] : [note],
            };
        }
    }

    /// <summary>囲みが巻き戻った後の、利用者が差し替えた元のコレクションのメモ（差し替えたコレクションは利用者の物なので、外したメモを戻さない）</summary>
    public IReadOnlyList<int> RestoredReplaced =>
        Hand != RestoredHand.ReplaceCollection ? []
        : Write == RestoredWrite.RemoveChild ? [11, 12]
        : [10];
}

public sealed partial class UserTriggerSqlServerGridRuntimeTests
{
    [Theory(
        DisplayName = "[SQL Server の保存] 外のトランザクションが巻き戻した行は、保存の後の手を残して保存前の姿へ戻り、確定した行は動かない"
    )]
    [InlineData(OuterTransaction.RolledBack)]
    [InlineData(OuterTransaction.Completed)]
    public async Task Rows_ReturnToTheirStateBeforeRolledBackSave(OuterTransaction outer)
    {
        var clock = Stopwatch.StartNew();
        await using var world = await TriggerGridWorld.CreateAsync(
            fixture,
            TriggerGridBackend.Ado,
            withHook: false,
            Ct
        );
        var problems = new List<string>();

        foreach (var restoredCase in RestoredCase.All)
        {
            var (expected, actual) = await world.RunRestoredAsync(restoredCase, outer);

            if (expected != actual)
            {
                problems.Add(
                    $"{restoredCase.Write} {restoredCase.Hand} {restoredCase.First}\n  期待 {expected}\n  実際 {actual}"
                );
            }
        }

        output.WriteLine(
            $"{RestoredCase.All.Count} 組・{clock.Elapsed.TotalSeconds:F1} 秒・食い違い {problems.Count}"
        );
        Assert.True(problems.Count == 0, string.Join('\n', problems.Take(20)));
    }
}

public sealed partial class TriggerGridWorld
{
    /// <summary>囲みの中で書いて手を入れ、囲みを閉じてから、最初に読むものの順に読む</summary>
    /// <returns>期待と実際（巻き戻る囲みは保存前の姿、確定する囲みは閉じる前の姿が期待）</returns>
    public async Task<(string Expected, string Actual)> RunRestoredAsync(
        RestoredCase restoredCase,
        OuterTransaction outer
    )
    {
        await SeedRestoredAsync();
        var rows = await RowsAsync(restoredCase.Write);
        var before = rows.Versions;
        var open = "";
        EntityBaseCore? copy = null;
        await OuterScope.RunAsync(
            outer,
            () => WriteRestoredAsync(restoredCase.Write, rows),
            _cancellationToken,
            () =>
            {
                Apply(restoredCase.Hand, rows);
                open = rows.Describe(before);
                copy = rows.Note.Clone();
            }
        );

        var read = await ReadFirstAsync();

        if (restoredCase.SavesAgain)
        {
            var actual =
                $"{await OutcomeAsync(() => SaveRootAsync(rows.Root!))} [{await StoredAsync()}]";
            return ($"{ExpectedRead()}{await ExpectedSaveAsync()}", $"{read}{actual}");
        }

        var described = rows.Describe(before);
        // 値を写す読みは、行の状態を読んで戻し終えた後の、同じ読みと同じ
        var expectedRead = CopiedRead() ?? ExpectedRead();
        return (
            $"{expectedRead}{(outer == OuterTransaction.Completed ? open : ExpectedRows())}",
            $"{read}{described}"
        );

        async Task<string> ReadFirstAsync()
        {
            switch (restoredCase.First)
            {
                case RestoredFirstRead.Save:
                    return "";
                case RestoredFirstRead.State:
                    _ = rows.Note.RowState;
                    return "";
                case RestoredFirstRead.KeptMark:
                    _ = rows.Note.IsKeptBySave;
                    return "";
                case RestoredFirstRead.Children:
                    _ = rows.Root!.EnumerateCascadeChildren().Count();
                    return "";
                case RestoredFirstRead.Version:
                    var version = rows.Note.RowVer;
                    var first = await UpdateCopyAsync(version);
                    await _fixture.ExecuteAsync(
                        $"UPDATE gadget_notes SET note = N'other' WHERE note_id = {Target}",
                        _cancellationToken
                    );
                    return $"版 {RestoredRows.Version(version, before.Note)} {first}・{await UpdateCopyAsync(version)}｜";
                case RestoredFirstRead.VersionThenSave:
                    return $"版 {RestoredRows.Version(rows.Note.RowVer, before.Note)}｜";
                case RestoredFirstRead.ForeignKey:
                    return $"親 {rows.Note.GadgetId?.Value}｜";
                case RestoredFirstRead.Collection or RestoredFirstRead.CollectionThenSave:
                    return $"下 {string.Join(',', rows.Root!.GadgetNotes.Select(row => row.NoteId.Value))}｜";
                default:
                    return CopiedRead()!;
            }
        }

        // 先に読んだ版を別の実体へ移して更新する（画面や別の処理へ渡した形）
        Task<string> UpdateCopyAsync(RowVerValue? version) =>
            OutcomeAsync(async () =>
                $"{await _client.GetRequiredService<IGadgetNoteRemoteRepository>().UpdateAsync(
                    new GadgetNoteEntity
                    {
                        NoteId = NoteIdValue.Create(Target),
                        GadgetId = rows.Note.GadgetId!,
                        Note = NoteValue.Create("copied"),
                        RowVer = version!,
                    },
                    cancellationToken: _cancellationToken
                )}"
            );

        string? CopiedRead()
        {
            EntityBaseCore row = (EntityBaseCore?)rows.Root ?? rows.Note;

            switch (restoredCase.First)
            {
                case RestoredFirstRead.Json:
                    return $"{row.ToJson()}｜";
                case RestoredFirstRead.Clone:
                    return $"{row.Clone().ToJson()}｜";
                case RestoredFirstRead.SameValues:
                    return $"{rows.Note.HasSameValues(copy)}｜";
                case RestoredFirstRead.SameValuesAsOther:
                    return $"{copy!.HasSameValues(rows.Note)}｜";
                case RestoredFirstRead.ValueHash:
                    return $"{rows.Note.GetValueHashCode()}｜";
                case RestoredFirstRead.EditModel when rows.Root is null:
                    return $"{DescribeModel(new GadgetNoteMapper().CreateEditModel(rows.Note))}｜";
                case RestoredFirstRead.EditModel:
                    var model = new GadgetMapper().CreateEditModel(rows.Root);
                    return $"{model.RowState} {model.RowVer}・{string.Join(',', model.GadgetNotes.Select(DescribeModel))}｜";
                default:
                    return null;
            }
        }

        static string DescribeModel(GadgetNoteEditModel note) =>
            $"{note.NoteId} {note.RowState} {note.RowVer} {note.GadgetId}";

        string ExpectedRead()
        {
            switch (restoredCase.First)
            {
                case RestoredFirstRead.Version:
                    var (first, afterOther) = restoredCase.StaleVersionOutcomes(outer);
                    return $"版 {restoredCase.UnresolvedVersion} {first}・{afterOther}｜";
                case RestoredFirstRead.VersionThenSave:
                    return $"版 {restoredCase.UnresolvedVersion}｜";
                case RestoredFirstRead.ForeignKey:
                    return $"親 {restoredCase.UnresolvedForeignKey}｜";
                case RestoredFirstRead.Collection or RestoredFirstRead.CollectionThenSave:
                    return $"下 {string.Join(',', restoredCase.UnresolvedChildren)}｜";
                default:
                    return "";
            }
        }

        string ExpectedRows()
        {
            var version = restoredCase.IsNew ? "無し" : "前";
            var foreignKey = restoredCase.Write is RestoredWrite.Add or RestoredWrite.AddThenUpdate
                ? "-"
                : "1";
            var noteVersion = restoredCase.Hand == RestoredHand.ChangeVersion ? "後" : version;
            var note =
                $"メモ {restoredCase.RestoredState} 印 {restoredCase.RestoredMark} 版 {noteVersion} 親 {foreignKey}";
            return restoredCase.IsDirect
                ? note
                : $"{note}・親 {restoredCase.RestoredRootState} 印 {restoredCase.RestoredRootMark} 版 {version}・下 {string.Join(',', restoredCase.RestoredChildren)}・差し替える前 {string.Join(',', restoredCase.RestoredReplaced)}";
        }

        // 期待の姿を初めから組んだグラフを、囲まずに保存した答え
        async Task<string> ExpectedSaveAsync()
        {
            if (outer == OuterTransaction.RolledBack)
            {
                await SeedRestoredAsync();
                var expected = await RowsAsync(restoredCase.Write);

                if (restoredCase.Write == RestoredWrite.AddThenUpdate)
                {
                    EditAgain(expected);
                }

                Apply(restoredCase.Hand, expected);
                expected.Note.RowState = restoredCase.RestoredState;
                expected.Root!.RowState = restoredCase.RestoredRootState;
                var held = expected.Root.GadgetNotes.Append(expected.Note).ToList();
                expected.Root.GadgetNotes =
                [
                    .. restoredCase.RestoredChildren.Select(id =>
                        held.First(row => row.NoteId.Value == id)
                    ),
                ];
                return $"{await OutcomeAsync(() => SaveRootAsync(expected.Root))} [{await StoredAsync()}]";
            }

            await SeedRestoredAsync();
            var plain = await RowsAsync(restoredCase.Write);
            await WriteRestoredAsync(restoredCase.Write, plain);
            Apply(restoredCase.Hand, plain);
            return $"{await OutcomeAsync(() => SaveRootAsync(plain.Root!))} [{await StoredAsync()}]";
        }
    }

    private Task SeedRestoredAsync() =>
        _fixture.ExecuteAsync(
            ClearSql
                + "INSERT INTO gadgets (gadget_id, name) VALUES (1, N'stored'); "
                + "INSERT INTO gadget_notes (note_id, gadget_id, note) VALUES (10, 1, N'stored'), (11, 1, N'stored'), (12, 1, N'stored')",
            _cancellationToken
        );

    private async Task<RestoredRows> RowsAsync(RestoredWrite write)
    {
        switch (write)
        {
            case RestoredWrite.DirectInsert:
                await _fixture.ExecuteAsync(
                    "DELETE FROM gadget_notes WHERE note_id = 10",
                    _cancellationToken
                );
                return new(null, NewNote(Target));
            case RestoredWrite.DirectUpdate:
                var stored = await NoteAsync(Target);
                stored.Note = NoteValue.Create("first");
                return new(null, stored);
            case RestoredWrite.Add or RestoredWrite.AddThenUpdate:
                await _fixture.ExecuteAsync("DELETE FROM gadget_notes", _cancellationToken);
                var added = new GadgetEntity
                {
                    GadgetId = GadgetIdValue.Create(3),
                    Name = NameValue.Create("first"),
                };
                var addedNote = new GadgetNoteEntity
                {
                    NoteId = NoteIdValue.Create(Target),
                    Note = NoteValue.Create("first"),
                };
                added.GadgetNotes.Add(addedNote);
                added.MarkAdded(includeChildren: true);
                return new(added, addedNote);
        }

        var root = await GadgetAsync(1);
        var note = await NoteAsync(Target);

        if (write is RestoredWrite.Update or RestoredWrite.UpdateSavedRows)
        {
            root.GadgetNotes.Add(note);

            if (write == RestoredWrite.UpdateSavedRows)
            {
                Edit("saved");
                await SaveRootAsync(root);
            }

            Edit("first");
        }
        else
        {
            root.GadgetNotes.Add(await NoteAsync(11));
            root.GadgetNotes.Add(note);
            root.GadgetNotes.Add(await NoteAsync(12));
            note.MarkRemoved();
        }

        return new(root, note);

        void Edit(string value)
        {
            root.Name = NameValue.Create(value);
            note.Note = NoteValue.Create(value);
            root.MarkUpdated();
            note.MarkUpdated();
        }
    }

    private async Task<string> WriteRestoredAsync(RestoredWrite write, RestoredRows rows)
    {
        var notes = _client.GetRequiredService<IGadgetNoteRemoteRepository>();

        switch (write)
        {
            case RestoredWrite.DirectInsert:
                await notes.InsertAsync(rows.Note, _cancellationToken);
                return "inserted";
            case RestoredWrite.DirectUpdate:
                return $"{await notes.UpdateAsync(rows.Note, cancellationToken: _cancellationToken)}";
            case RestoredWrite.AddThenUpdate:
                await SaveRootAsync(rows.Root!);
                EditAgain(rows);
                rows.Root!.MarkUpdated();
                rows.Note.MarkUpdated();
                return await SaveRootAsync(rows.Root);
            default:
                return await SaveRootAsync(rows.Root!);
        }
    }

    private static void EditAgain(RestoredRows rows)
    {
        rows.Root!.Name = NameValue.Create("again");
        rows.Note.Note = NoteValue.Create("again");
    }

    private async Task<string> SaveRootAsync(GadgetEntity root) =>
        $"{(await _client.GetRequiredService<IGadgetRemoteRepository>().SaveAsync(root, cancellationToken: _cancellationToken)).Count}";

    private static void Apply(RestoredHand hand, RestoredRows rows)
    {
        switch (hand)
        {
            case RestoredHand.Edit:
                rows.Note.Note = NoteValue.Create("edited");
                break;
            case RestoredHand.MarkUpdated:
                rows.Note.MarkUpdated();
                break;
            case RestoredHand.MarkRemoved:
                rows.Note.MarkRemoved();
                break;
            case RestoredHand.MarkAdded:
                rows.Note.MarkAdded();
                break;
            case RestoredHand.MarkUnchanged:
                rows.Note.MarkUnchanged();
                break;
            case RestoredHand.RekeyAndMarkAdded:
                rows.Note.NoteId = NoteIdValue.Create(77);
                rows.Note.MarkAdded();
                break;
            case RestoredHand.ReplaceCollection:
                rows.Replaced = rows.Root!.GadgetNotes;
                rows.Root.GadgetNotes = [];
                break;
            case RestoredHand.ClearCollection:
                rows.Root!.GadgetNotes.Clear();
                break;
            case RestoredHand.PutBack:
                rows.Root!.GadgetNotes.Remove(rows.Note);
                ((List<GadgetNoteEntity>)rows.Root.GadgetNotes).Insert(0, rows.Note);
                break;
            case RestoredHand.ClearKeptMark:
                rows.Note.IsKeptBySave = null;
                break;
            case RestoredHand.ChangeVersion:
                rows.Note.RowVer = RowVerValue.Create([1, 2, 3, 4, 5, 6, 7, 8]);
                break;
        }
    }

    /// <summary>囲みの中で書く行</summary>
    /// <param name="Root">親（直接の書き込みには無い）</param>
    /// <param name="Note">手を入れるメモ</param>
    private sealed record RestoredRows(GadgetEntity? Root, GadgetNoteEntity Note)
    {
        /// <summary>利用者が差し替えた、元のコレクション（差し替えていなければ空）</summary>
        public IEnumerable<GadgetNoteEntity> Replaced { get; set; } = [];

        /// <summary>メモと親の、手元の版</summary>
        public (RowVerValue? Note, RowVerValue? Root) Versions => (Note.RowVer, Root?.RowVer);

        /// <summary>状態・印・版・外部キーと、親の下のメモ・差し替えた元のコレクションのメモ</summary>
        public string Describe((RowVerValue? Note, RowVerValue? Root) before)
        {
            var note =
                $"メモ {Note.RowState} 印 {Mark(Note)} 版 {Version(Note.RowVer, before.Note)} 親 {(Note.GadgetId is { } key ? $"{key.Value}" : "-")}";

            if (Root is null)
            {
                return note;
            }

            var children = Root.EnumerateCascadeChildren()
                .Select(row => ((GadgetNoteEntity)row).NoteId.Value);
            return $"{note}・親 {Root.RowState} 印 {Mark(Root)} 版 {Version(Root.RowVer, before.Root)}・下 {string.Join(',', children.ToList())}・差し替える前 {string.Join(',', Replaced.Select(row => row.NoteId.Value))}";
        }

        private static string Mark(EntityBaseCore row) => row.IsKeptBySave?.ToString() ?? "-";

        /// <summary>版が、囲みの前の版と同じか</summary>
        public static string Version(RowVerValue? now, RowVerValue? before) =>
            now is null ? "無し"
            : now.Equals(before) ? "前"
            : "後";
    }
}
