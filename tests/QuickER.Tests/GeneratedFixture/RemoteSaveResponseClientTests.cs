using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Xunit;
using Bin = QuickER.Tests.GeneratedBinaryFixture;

// 生成フィクスチャ自身の namespace に置く＝RowState などが他フィクスチャの同名型と曖昧にならないようにする
namespace QuickER.Tests.GeneratedConcurrencyFixture;

/// <summary>
/// リモートのクライアントが、保存の応答に載った「保存した行の列の値」を書き戻すことを、応答を差し替えた HTTP で検証する
/// （ConcurrencyFixture の生成クライアント・DB とサーバーは使わない）
/// </summary>
/// <remarks>
/// 値（<c>Saved</c>・<c>Unsaved</c>）と行の状態（<c>States</c>）と、飛ばした行（<c>SkippedRows</c>）・消した行（<c>Deleted</c>）は位置で
/// 照合し、版も値が運ぶ。どれかの欄を持たない応答と、値か状態の数が行の数と合わない応答と、飛ばした行・消した行の位置が範囲の外か同じ
/// 位置を 2 回名指す応答（別の版の QuickER で生成したサーバー）は、名指しの <see cref="InvalidOperationException"/> で断る。
/// </remarks>
public sealed class RemoteSaveResponseClientTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    /// <summary>値が運ぶ版（"CQo=" = 09 0A）</summary>
    private const string ValuesVersion = "CQo=";

    private static HttpGadgetRemoteRepository Client(string responseBody) =>
        new(
            new HttpClient(new StubHandler(responseBody))
            {
                BaseAddress = new Uri("http://localhost/quicker/"),
            }
        );

    private static GadgetEntity NewGadget(int id)
    {
        var gadget = new GadgetEntity
        {
            GadgetId = GadgetIdValue.Create(id),
            Name = NameValue.Create("local"),
        };
        gadget.MarkAdded();
        return gadget;
    }

    [Fact(
        DisplayName = "リモートの保存: 応答の値（版を含む）が位置で書き戻され、サーバーのフックが主キーを変えた行にも届く"
    )]
    public async Task Save_WritesBackValues_IncludingVersionOfRowWithChangedKey()
    {
        var gadget = NewGadget(1);
        var repository = Client(
            $$"""
            {"Affected":1,
             "SkippedRows":[],
             "Saved":[{"GadgetId":5,"Name":"server","RowVer":"{{ValuesVersion}}"}],
             "Unsaved":[null],"States":["Unchanged"],"Deleted":[]}
            """
        );

        await repository.SaveAsync(gadget, cancellationToken: Ct);

        gadget.GadgetId.Value.Should().Be(5, "サーバーのフックが決めた主キー");
        gadget.Name.Value.Should().Be("server");
        gadget.RowVer.Value.Should().Equal([0x09, 0x0A]);
        gadget.RowState.Should().Be(RowState.Unchanged);
    }

    [Fact(
        DisplayName = "リモートの保存・挿入・更新: 値の欄が無い応答（別の版の QuickER で生成したサーバー）は、生成し直す案内の例外で断り、手元の行を変えない"
    )]
    public async Task Responses_WithoutValues_AreRefused()
    {
        var saved = NewGadget(1);
        var save = () => Client("""{"Affected":1}""").SaveAsync(saved, cancellationToken: Ct);
        (await save.Should().ThrowAsync<InvalidOperationException>()).WithMessage(
            "*'Saved'*different versions of QuickER*"
        );
        saved.RowState.Should().Be(RowState.Added);

        var inserted = NewGadget(1);
        var insert = () => Client("{}").InsertAsync(inserted, Ct);
        (await insert.Should().ThrowAsync<InvalidOperationException>()).WithMessage(
            "*'Values'*different versions of QuickER*"
        );
        inserted.Name.Value.Should().Be("local");

        var updated = NewGadget(1);
        updated.RowVer = RowVerValue.Create([0x00]);
        updated.MarkUpdated();
        var update = () =>
            Client("""{"Updated":true}""").UpdateAsync(updated, cancellationToken: Ct);
        (await update.Should().ThrowAsync<InvalidOperationException>()).WithMessage(
            "*'Values'*different versions of QuickER*"
        );
        updated.RowVer.Value.Should().Equal([0x00]);
    }

    [Fact(
        DisplayName = "リモートの保存: SkippedRows が位置で名指す行は、飛ばした操作として結果に載り（フックの型は運ばない）、状態を残す"
    )]
    public async Task Save_SkippedRows_ReportsTheSkipAndKeepsTheRow()
    {
        var gadget = NewGadget(1);
        var repository = Client(
            """
            {"Affected":0,"SkippedRows":[{"Position":0,"Operation":"Insert","Reason":"held"}],"Saved":[null],"Unsaved":[null],"States":["Added"],"Deleted":[]}
            """
        );

        var result = await repository.SaveAsync(gadget, cancellationToken: Ct);

        result.Count.Should().Be(0);
        var skipped = result.Skipped.Should().ContainSingle().Subject;
        skipped.Entity.Should().BeSameAs(gadget);
        skipped.Key.Should().Be(GadgetIdValue.Create(1));
        skipped.Operation.Should().Be(SaveOperation.Insert);
        skipped.Reason.Should().Be("held");
        skipped.HookTypeName.Should().BeNull("フックの型はサーバーの型なので運ばない");
        gadget.RowState.Should().Be(RowState.Added);
        gadget.Name.Value.Should().Be("local");
    }

    [Theory(
        DisplayName = "リモートの保存: SkippedRows・Deleted・States が無い、範囲の外の位置か同じ位置を 2 回名指す、状態の数が違う応答は、生成し直す案内の例外で断り、手元の行を変えない"
    )]
    [InlineData(""","Deleted":[],"States":["Unchanged"]""", "*'SkippedRows'*")]
    [InlineData(
        ""","SkippedRows":[{"Position":1,"Operation":"Insert"}],"Deleted":[],"States":["Unchanged"]""",
        "*skipped row at position 1*"
    )]
    [InlineData(
        ""","SkippedRows":[{"Position":-1,"Operation":"Insert"}],"Deleted":[],"States":["Unchanged"]""",
        "*skipped row at position -1*"
    )]
    [InlineData(
        ""","SkippedRows":[{"Position":0,"Operation":"Insert"},{"Position":0,"Operation":"Update"}],"Deleted":[],"States":["Unchanged"]""",
        "*skipped row at position 0*named twice*"
    )]
    [InlineData(""","SkippedRows":[],"States":["Unchanged"]""", "*'Deleted'*")]
    [InlineData(
        ""","SkippedRows":[],"Deleted":[1],"States":["Unchanged"]""",
        "*deleted row at position 1*"
    )]
    [InlineData(
        ""","SkippedRows":[],"Deleted":[-1],"States":["Unchanged"]""",
        "*deleted row at position -1*"
    )]
    [InlineData(
        ""","SkippedRows":[],"Deleted":[0,0],"States":["Unchanged"]""",
        "*deleted row at position 0*named twice*"
    )]
    [InlineData(""","SkippedRows":[],"Deleted":[]""", "*'States'*")]
    [InlineData(""","SkippedRows":[],"Deleted":[],"States":[]""", "*0 'States' values for 1 rows*")]
    [InlineData(
        ""","SkippedRows":[],"Deleted":[],"States":["Unchanged","Unchanged"]""",
        "*2 'States' values for 1 rows*"
    )]
    public async Task Save_MismatchedRows_IsRefused(string fields, string message)
    {
        var gadget = NewGadget(1);
        var repository = Client(
            $$"""
            {"Affected":0,"Saved":[{"Name":"server"}],"Unsaved":[null]{{fields}}}
            """
        );

        var save = () => repository.SaveAsync(gadget, cancellationToken: Ct);

        (await save.Should().ThrowAsync<InvalidOperationException>())
            .WithMessage(message)
            .And.Message.Should()
            .Contain("different versions of QuickER");
        gadget.Name.Value.Should().Be("local");
        gadget.RowState.Should().Be(RowState.Added);
    }

    [Fact(
        DisplayName = "リモートの保存: 値の数が行の数と合わない応答は、数を名指しした例外で断り、手元の行を変えない"
    )]
    public async Task Save_MismatchedValueCount_IsRefused()
    {
        var gadget = NewGadget(1);
        var repository = Client(
            """
            {"Affected":1,"Saved":[{"Name":"a"},{"Name":"b"}],"Unsaved":[null]}
            """
        );

        var save = () => repository.SaveAsync(gadget, cancellationToken: Ct);

        (await save.Should().ThrowAsync<InvalidOperationException>()).WithMessage(
            "*2 'Saved' values for 1 rows*"
        );
        gadget.Name.Value.Should().Be("local");
        gadget.RowState.Should().Be(RowState.Added);
    }

    [Fact(DisplayName = "リモートの保存: 飛ばした行は、Unsaved の値が書き戻され、状態を残す")]
    public async Task Save_SkippedRow_WritesBackUnsavedValuesAndKeepsState()
    {
        var gadget = NewGadget(1);
        var repository = Client(
            """
            {"Affected":0,"SkippedRows":[{"Position":0,"Operation":"Insert","Reason":null}],"Saved":[null],
             "Unsaved":[{"GadgetId":1,"Name":"hook"}],"States":["Added"],"Deleted":[]}
            """
        );

        await repository.SaveAsync(gadget, cancellationToken: Ct);

        gadget.Name.Value.Should().Be("hook", "サーバーのフックが飛ばす前に書いた値");
        gadget.RowState.Should().Be(RowState.Added);
    }

    [Fact(DisplayName = "リモートの保存: 削除した行は、Unsaved の値が書き戻され、Removed のまま")]
    public async Task Save_RemovedRow_WritesBackUnsavedValuesAndStaysRemoved()
    {
        var gadget = NewGadget(1);
        gadget.MarkRemoved();
        var repository = Client(
            """
            {"Affected":1,"SkippedRows":[],"Saved":[],
             "Unsaved":[{"GadgetId":1,"Name":"hook-delete"}],"States":["Removed"],"Deleted":[0]}
            """
        );

        var result = await repository.SaveAsync(gadget, cancellationToken: Ct);

        result.Deleted.Should().ContainSingle().Which.Should().BeSameAs(gadget);
        gadget.Name.Value.Should().Be("hook-delete", "サーバーのフックが削除の前に書いた値");
        gadget.RowState.Should().Be(RowState.Removed);
    }

    [Fact(
        DisplayName = "リモートの保存: Unsaved の数が行の数と合わない応答は、数を名指しした例外で断り、手元の行を変えない"
    )]
    public async Task Save_MismatchedUnsavedCount_IsRefused()
    {
        var gadget = NewGadget(1);
        var repository = Client(
            """
            {"Affected":0,"SkippedRows":[],"Saved":[null],
             "Unsaved":[{"Name":"a"},{"Name":"b"}]}
            """
        );

        var save = () => repository.SaveAsync(gadget, cancellationToken: Ct);

        (await save.Should().ThrowAsync<InvalidOperationException>()).WithMessage(
            "*2 'Unsaved' values for 1 rows*"
        );
        gadget.Name.Value.Should().Be("local");
        gadget.RowState.Should().Be(RowState.Added);
    }

    [Fact(
        DisplayName = "リモートの保存の応答: Unsaved・States・Deleted は位置でない init プロパティのまま JSON を往復し（状態は名前で書く）、知らない欄は読み捨てる"
    )]
    public void SaveResult_InitPropertiesRoundTripAndUnknownFieldsAreIgnored()
    {
        var result = new RemoteSaveResult(1, null, [null])
        {
            Unsaved = [new() { ["Name"] = JsonSerializer.SerializeToElement("x") }],
            States = [RowState.Unchanged],
            Deleted = [0],
        };

        var json = JsonSerializer.Serialize(result, RemoteJson.Options);
        var read = JsonSerializer.Deserialize<RemoteSaveResult>(json, RemoteJson.Options)!;

        json.Should().Contain("\"States\":[\"Unchanged\"]").And.Contain("\"Deleted\":[0]");
        read.Unsaved.Should().ContainSingle().Which!["Name"].GetString().Should().Be("x");
        read.States.Should().Equal(RowState.Unchanged);
        read.Deleted.Should().Equal(0);

        // 知らない欄は読み捨て、無い欄は null で読む（クライアントは null の欄を断る）
        var withUnknown = JsonSerializer.Deserialize<RemoteSaveResult>(
            """{"Affected":2,"FieldFromTheFuture":[1]}""",
            RemoteJson.Options
        )!;
        withUnknown.Affected.Should().Be(2);
        withUnknown.Unsaved.Should().BeNull();
        withUnknown.States.Should().BeNull();
        withUnknown.Deleted.Should().BeNull();
    }

    [Fact(DisplayName = "リモートの挿入: 応答の値（版を含む）が書き戻される")]
    public async Task Insert_WritesBackValues()
    {
        var gadget = NewGadget(1);
        var repository = Client(
            $$$"""
            {"Values":{"Name":"server","RowVer":"{{{ValuesVersion}}}"}}
            """
        );

        await repository.InsertAsync(gadget, Ct);

        gadget.Name.Value.Should().Be("server");
        gadget.RowVer.Value.Should().Equal([0x09, 0x0A]);
    }

    [Fact(DisplayName = "リモートの更新: 応答の値（版を含む）が書き戻される")]
    public async Task Update_WritesBackValues()
    {
        var gadget = NewGadget(1);
        gadget.RowVer = RowVerValue.Create([0x00]);
        gadget.MarkUpdated();
        var repository = Client(
            $$$"""
            {"Updated":true,"Values":{"Name":"server","RowVer":"{{{ValuesVersion}}}"}}
            """
        );

        (await repository.UpdateAsync(gadget, cancellationToken: Ct)).Should().BeTrue();

        gadget.Name.Value.Should().Be("server");
        gadget.RowVer.Value.Should().Equal([0x09, 0x0A]);
    }

    [Fact(
        DisplayName = "リモートの保存: 外部キーと持っている親が食い違うグラフは、送る前に直結と同じ例外で断る"
    )]
    public async Task Save_InconsistentGraph_IsRejectedBeforeSending()
    {
        var handler = new StubHandler("{}");
        var repository = new HttpGadgetRemoteRepository(
            new HttpClient(handler) { BaseAddress = new Uri("http://localhost/quicker/") }
        );
        var gadget = NewGadget(1);
        var note = new GadgetNoteEntity
        {
            NoteId = NoteIdValue.Create(10),
            GadgetId = GadgetIdValue.Create(2),
            Note = NoteValue.Create("n"),
        };
        note.MarkAdded();
        gadget.GadgetNotes.Add(note);

        var single = () => repository.SaveAsync(gadget, cancellationToken: Ct);
        var many = () => repository.SaveAsync([gadget], cancellationToken: Ct);

        (await single.Should().ThrowAsync<InvalidOperationException>()).WithMessage(
            "*GadgetNoteEntity*GadgetNotes*"
        );
        await many.Should().ThrowAsync<InvalidOperationException>();
        handler.Requests.Should().Be(0);
    }

    /// <summary>待つ間の操作 × 単数か複数の保存か（<see cref="Save_GraphChangedWhileWaiting"/>）</summary>
    public static TheoryData<string, bool, string> WaitingEdits()
    {
        var rows = new TheoryData<string, bool, string>();

        foreach (
            var (edit, expected) in new[]
            {
                ("nothing", "kit server v2 Unchanged | [110 Unchanged, 111 Unchanged] | -"),
                ("reorder", "kit server v2 Unchanged | [111 Unchanged, 110 Unchanged] | -"),
                (
                    "add-part-first",
                    "kit server v2 Unchanged | [12 Added, 110 Unchanged, 111 Unchanged] | -"
                ),
                ("take-part-out", "kit server v2 Unchanged | [111 Unchanged] | 110 Unchanged"),
                // 版だけが動いた応答は、利用者の変更に数えない
                ("version-only", "kit local v2 Unchanged | [110 Unchanged, 111 Unchanged] | -"),
                (
                    "version-only-edit-kit",
                    "kit mine v2 Updated+ | [110 Unchanged, 111 Unchanged] | -"
                ),
                ("edit-kit", "kit mine v2 Updated+ | [110 Unchanged, 111 Unchanged] | -"),
                (
                    "edit-kit-only-a-value",
                    "kit mine v2 Updated+ | [110 Unchanged, 111 Unchanged] | -"
                ),
                // 値を変えてから変更なしへ戻しても、保存が書いた値と違うので次の保存に回る
                (
                    "edit-kit-then-mark-unchanged",
                    "kit mine v2 Updated+ | [110 Unchanged, 111 Unchanged] | -"
                ),
                ("edit-part-key", "kit server v2 Unchanged | [77 Updated+, 111 Unchanged] | -"),
                ("mark-kit-updated", "kit server v2 Updated+ | [110 Unchanged, 111 Unchanged] | -"),
                ("remove-kit", "kit server v2 Removed+ | [110 Unchanged, 111 Unchanged] | -"),
                ("remove-part", "kit server v2 Unchanged | [110 Removed+, 111 Unchanged] | -"),
                // 送る前に消した部品はコレクションから外れ、待つ間に消す印を付けた部品は残る
                (
                    "sent-removed-and-remove-other",
                    "kit server v2 Unchanged | [111 Removed+] | 110 Removed"
                ),
                // 送った消す印を待つ間に外した部品は、利用者の状態のまま残る（保存は書いていない）
                (
                    "sent-removed-and-unmark",
                    "kit server v2 Unchanged | [110 Updated, 111 Unchanged] | -"
                ),
                // 消えた行でも、値を変えてから変更なしへ戻せば次の保存に回る（その保存が NotFound で知らせる）
                (
                    "sent-removed-and-edit-then-mark-unchanged",
                    "kit server v2 Unchanged | [77 Updated, 111 Unchanged] | -"
                ),
                // 変更なしで送った部品は、待つ間に変えても、保存が書いた行ではない
                (
                    "sent-unchanged-and-edit",
                    "kit server v2 Unchanged | [77 Updated+, 111 Unchanged] | -"
                ),
                // 飛ばした行は状態を残し、待つ間に変えた列だけが手元の値のまま
                ("skipped-kit-edited", "kit mine v2 Added | [110 Unchanged, 111 Unchanged] | -"),
                // 子へ及ばない保存は、子に触らない
                ("no-cascade-edit-kit", "kit mine v2 Updated+ | [10 Added, 11 Added] | -"),
                ("no-cascade-sent-removed", "kit server v2 Unchanged | [10 Removed, 11 Added] | -"),
                // 削除を飛ばした部品は、消す印のままコレクションに残る
                (
                    "skipped-sent-removed",
                    "kit server v2 Unchanged | [110 Removed, 111 Unchanged] | -"
                ),
                // 削除が及ばない保存は、消した行の下に触らない
                (
                    "no-cascade-delete-below-removed",
                    "kit server v2 Removed | [10 Added, 11 Added] | -"
                ),
                // 削除が及ぶ保存は、子へ及ばない保存でも、消した行の下に状態と値を書き戻す（コレクションからは外さない）
                (
                    "no-cascade-save-below-removed",
                    "kit server v2 Removed | [110 Updated, 111 Removed] | -"
                ),
                // 消した親のコレクションからは、下で消えた行も外さない。削除を飛ばした親からも外さない（直結と同じ）
                ("below-removed", "kit server v2 Removed | [110 Updated, 111 Removed] | -"),
                ("skipped-below-removed", "kit server v2 Removed | [110 Updated, 111 Removed] | -"),
                // 保存が下を歩いたかは、送った状態でなく応答で決める（サーバーのフックが、下へ進む前に削除の印を付け外しできる）
                (
                    "no-cascade-delete-hook-kept-kit",
                    "kit server v2 Unchanged | [110 Unchanged, 111 Unchanged] | -"
                ),
                (
                    "no-cascade-save-hook-kept-kit",
                    "kit server v2 Unchanged | [10 Added, 11 Added] | -"
                ),
                (
                    "no-cascade-delete-hook-removed-kit",
                    "kit server v2 Removed | [77 Unchanged, 11 Added] | -"
                ),
                (
                    "no-cascade-delete-skipped-kit",
                    "kit server v2 Removed | [10 Added, 11 Added] | -"
                ),
                // 挿入か更新を飛ばした行の下は、残した行の下と同じに歩く
                (
                    "no-cascade-delete-skipped-insert",
                    "kit server v2 Added | [110 Unchanged, 111 Unchanged] | -"
                ),
                // フックが飛ばした後に変更なしへ戻した行は、保存が書いた行ではない
                (
                    "skipped-kit-marked-unchanged-and-edit",
                    "kit mine v2 Updated | [110 Unchanged, 111 Unchanged] | -"
                ),
            }
        )
        {
            rows.Add(edit, false, expected);
            rows.Add(edit, true, expected);
        }

        return rows;
    }

    [Theory(
        DisplayName = "リモートの保存: 応答を待つ間にグラフが変わっても、値は送った行の実体へ書き戻り、待つ間の変更は残る"
    )]
    [MemberData(nameof(WaitingEdits))]
    public async Task Save_GraphChangedWhileWaiting(string edit, bool many, string expected)
    {
        var cascadeDelete = !edit.StartsWith("no-cascade-delete", StringComparison.Ordinal);
        var cascadeSave =
            !cascadeDelete || !edit.StartsWith("no-cascade", StringComparison.Ordinal);
        var kit = new KitEntity
        {
            KitId = KitIdValue.Create(1),
            Code = CodeValue.Create("K1"),
            Name = NameValue.Create("local"),
        };
        kit.MarkAdded();
        var first = NewPart(10);
        var second = NewPart(11);
        var parts = new List<KitPartEntity> { first, second };
        kit.KitParts = parts;

        if (edit.Contains("sent-removed", StringComparison.Ordinal))
        {
            first.MarkRemoved();
        }

        if (
            edit.EndsWith("below-removed", StringComparison.Ordinal)
            || edit.EndsWith("hook-kept-kit", StringComparison.Ordinal)
            || edit == "no-cascade-delete-skipped-kit"
        )
        {
            kit.MarkRemoved();
        }

        if (edit is "sent-unchanged-and-edit" or "no-cascade-delete-hook-removed-kit")
        {
            first.MarkUnchanged();
        }

        const string KitValues = """{"KitId":1,"Code":"K1","Name":"server","RowVer":"CQo="}""";
        const string FirstValues = """{"PartId":110,"KitCode":"K1"}""";
        const string SecondValues = """{"PartId":111,"KitCode":"K1"}""";
        var body = edit switch
        {
            "sent-removed-and-remove-other"
            or "sent-removed-and-unmark"
            or "sent-removed-and-edit-then-mark-unchanged" =>
                $$"""{"Affected":3,"SkippedRows":[],"Saved":[{{KitValues}},{{SecondValues}}],"Unsaved":[null,{{FirstValues}},null],"States":["Unchanged","Removed","Unchanged"],"Deleted":[1]}""",
            "sent-unchanged-and-edit" =>
                $$"""{"Affected":2,"SkippedRows":[],"Saved":[{{KitValues}},null,{{SecondValues}}],"Unsaved":[null,null,null],"States":["Unchanged","Unchanged","Unchanged"],"Deleted":[]}""",
            "version-only" or "version-only-edit-kit" =>
                $$"""{"Affected":3,"SkippedRows":[],"Saved":[{{KitValues.Replace("server", "local", StringComparison.Ordinal)}},{{FirstValues}},{{SecondValues}}],"Unsaved":[null,null,null],"States":["Unchanged","Unchanged","Unchanged"],"Deleted":[]}""",
            "skipped-kit-marked-unchanged-and-edit" =>
                $$"""{"Affected":2,"SkippedRows":[{"Position":0,"Operation":"Insert"}],"Saved":[{{KitValues}},{{FirstValues}},{{SecondValues}}],"Unsaved":[null,null,null],"States":["Unchanged","Unchanged","Unchanged"],"Deleted":[]}""",
            "skipped-kit-edited" or "no-cascade-delete-skipped-insert" =>
                $$"""{"Affected":2,"SkippedRows":[{"Position":0,"Operation":"Insert"}],"Saved":[null,{{FirstValues}},{{SecondValues}}],"Unsaved":[{{KitValues}},null,null],"States":["Added","Unchanged","Unchanged"],"Deleted":[]}""",
            "skipped-sent-removed" =>
                $$"""{"Affected":2,"SkippedRows":[{"Position":1,"Operation":"Delete"}],"Saved":[{{KitValues}},{{SecondValues}}],"Unsaved":[null,{{FirstValues}},null],"States":["Unchanged","Removed","Unchanged"],"Deleted":[]}""",
            "no-cascade-edit-kit" or "no-cascade-sent-removed" =>
                $$"""{"Affected":1,"SkippedRows":[],"Saved":[{{KitValues}}],"Unsaved":[null,{{FirstValues}},{{SecondValues}}],"States":["Unchanged","Unchanged","Removed"],"Deleted":[]}""",
            "no-cascade-delete-hook-kept-kit" or "no-cascade-save-hook-kept-kit" =>
                $$"""{"Affected":3,"SkippedRows":[],"Saved":[],"Unsaved":[{{KitValues}},{{FirstValues}},{{SecondValues}}],"States":["Unchanged","Unchanged","Unchanged"],"Deleted":[]}""",
            "no-cascade-delete-hook-removed-kit" =>
                $$"""{"Affected":1,"SkippedRows":[],"Saved":[{{KitValues}},null,{{SecondValues}}],"Unsaved":[null,null,null],"States":["Removed","Unchanged","Unchanged"],"Deleted":[0]}""",
            "no-cascade-delete-skipped-kit" =>
                $$"""{"Affected":0,"SkippedRows":[{"Position":0,"Operation":"Delete"}],"Saved":[],"Unsaved":[{{KitValues}},{{FirstValues}},{{SecondValues}}],"States":["Removed","Unchanged","Unchanged"],"Deleted":[]}""",
            "skipped-below-removed" =>
                $$"""{"Affected":2,"SkippedRows":[{"Position":0,"Operation":"Delete"}],"Saved":[],"Unsaved":[{{KitValues}},{{FirstValues}},{{SecondValues}}],"States":["Removed","Updated","Removed"],"Deleted":[1,2]}""",
            "below-removed"
            or "no-cascade-delete-below-removed"
            or "no-cascade-save-below-removed" =>
                $$"""{"Affected":3,"SkippedRows":[],"Saved":[],"Unsaved":[{{KitValues}},{{FirstValues}},{{SecondValues}}],"States":["Removed","Updated","Removed"],"Deleted":[0,1,2]}""",
            _ =>
                $$"""{"Affected":3,"SkippedRows":[],"Saved":[{{KitValues}},{{FirstValues}},{{SecondValues}}],"Unsaved":[null,null,null],"States":["Unchanged","Unchanged","Unchanged"],"Deleted":[]}""",
        };
        var handler = new StubHandler(body)
        {
            WhileWaiting = () =>
            {
                switch (edit)
                {
                    case "reorder":
                        parts.Reverse();
                        break;
                    case "add-part-first":
                        parts.Insert(0, NewPart(12));
                        break;
                    case "take-part-out":
                        parts.Remove(first);
                        break;
                    case "edit-kit":
                        kit.Name = NameValue.Create("mine");
                        kit.MarkUpdated();
                        break;
                    case "edit-kit-only-a-value":
                    case "skipped-kit-edited":
                    case "skipped-kit-marked-unchanged-and-edit":
                    case "no-cascade-edit-kit":
                    case "version-only-edit-kit":
                        kit.Name = NameValue.Create("mine");
                        break;
                    case "edit-kit-then-mark-unchanged":
                        kit.Name = NameValue.Create("mine");
                        kit.MarkUnchanged();
                        break;
                    case "edit-part-key":
                    case "sent-unchanged-and-edit":
                    case "no-cascade-delete-hook-removed-kit":
                        first.PartId = PartIdValue.Create(77);
                        break;
                    case "sent-removed-and-edit-then-mark-unchanged":
                        first.PartId = PartIdValue.Create(77);
                        first.MarkUnchanged();
                        break;
                    case "mark-kit-updated":
                        kit.MarkUnchanged();
                        kit.MarkUpdated();
                        break;
                    case "remove-kit":
                        kit.MarkRemoved();
                        break;
                    case "remove-part":
                        first.MarkRemoved();
                        break;
                    case "sent-removed-and-remove-other":
                        second.MarkRemoved();
                        break;
                    case "sent-removed-and-unmark":
                        first.MarkUnchanged();
                        first.MarkUpdated();
                        break;
                }
            },
        };
        var repository = new HttpKitRemoteRepository(
            new HttpClient(handler) { BaseAddress = new Uri("http://localhost/quicker/") }
        );
        var options = new SaveOptions { CascadeSave = cascadeSave, CascadeDelete = cascadeDelete };

        await (
            many ? repository.SaveAsync([kit], options, Ct) : repository.SaveAsync(kit, options, Ct)
        );

        var version = kit.RowVer?.Value is [0x09, 0x0A] ? "v2" : "none";
        var outside = string.Join(
            ", ",
            new[] { first, second }.Where(part => !parts.Contains(part)).Select(PartText)
        );
        $"kit {kit.Name.Value} {version} {StateText(kit)} | [{string.Join(", ", parts.Select(PartText))}] | {(outside.Length == 0 ? "-" : outside)}"
            .Should()
            .Be(expected);

        static string PartText(KitPartEntity part) => $"{part.PartId.Value} {StateText(part)}";
    }

    private static KitPartEntity NewPart(int id)
    {
        var part = new KitPartEntity
        {
            PartId = PartIdValue.Create(id),
            KitCode = CodeValue.Create("K1"),
        };
        part.MarkAdded();
        return part;
    }

    /// <summary>
    /// 更新で送った部品に待つ間にしたこと × 応答の状態 × 消した行に載るか（<see cref="Save_ServerStateMeetsWaitingEdit"/>）
    /// </summary>
    /// <remarks>
    /// 期待は、部品の状態と、残した親のコレクションに残るか（<c>in</c>）外れるか（<c>out</c>）。
    /// </remarks>
    public static TheoryData<string, string, bool, string> ServerStates()
    {
        // 応答の状態：Unchanged・Updated・Removed・Added の順
        string[] states = ["Unchanged", "Updated", "Removed", "Added"];
        var rows = new TheoryData<string, string, bool, string>();

        foreach (
            var (edit, deleted, expected) in new (string, bool, string[])[]
            {
                ("nothing", false, ["Unchanged in", "Updated+ in", "Removed+ in", "Added+ in"]),
                // 消えた行でも、直接の接続と同じく、削除の印の無い行はコレクションに残る
                ("nothing", true, ["Unchanged in", "Updated in", "Removed out", "Added in"]),
                ("edit", false, ["Updated+ in", "Updated+ in", "Removed+ in", "Added+ in"]),
                ("edit", true, ["Unchanged in", "Updated in", "Removed out", "Added in"]),
                ("remove", false, ["Removed+ in", "Removed+ in", "Removed+ in", "Removed+ in"]),
                ("remove", true, ["Removed out", "Removed out", "Removed out", "Removed out"]),
                ("mark-added", false, ["Added+ in", "Added+ in", "Added+ in", "Added+ in"]),
                ("mark-added", true, ["Added in", "Added in", "Added in", "Added in"]),
                (
                    "edit-and-mark-added",
                    false,
                    ["Added+ in", "Added+ in", "Added+ in", "Added+ in"]
                ),
                ("edit-and-mark-added", true, ["Added in", "Added in", "Added in", "Added in"]),
                // 値を変えずに変更なしの印を付けた行は、利用者の状態のまま残る
                (
                    "mark-unchanged",
                    false,
                    ["Unchanged in", "Unchanged in", "Unchanged in", "Unchanged in"]
                ),
                (
                    "mark-unchanged",
                    true,
                    ["Unchanged in", "Unchanged in", "Unchanged in", "Unchanged in"]
                ),
                // 値を変えてから変更なしへ戻した行は、応答に依らず次の保存に回る
                (
                    "edit-then-mark-unchanged",
                    false,
                    ["Updated+ in", "Updated+ in", "Updated+ in", "Updated+ in"]
                ),
                (
                    "edit-then-mark-unchanged",
                    true,
                    ["Updated in", "Updated in", "Updated in", "Updated in"]
                ),
            }
        )
        {
            for (var index = 0; index < states.Length; index++)
            {
                rows.Add(edit, states[index], deleted, expected[index]);
            }
        }

        return rows;
    }

    [Theory(
        DisplayName = "リモートの保存: 行は応答の状態になり、待つ間に利用者が付けた状態は残り、消えた行は削除の印のときだけコレクションから外れる"
    )]
    [MemberData(nameof(ServerStates))]
    public async Task Save_ServerStateMeetsWaitingEdit(
        string edit,
        string state,
        bool deleted,
        string expected
    )
    {
        var part = NewPart(10);
        part.RowState = RowState.Updated;
        var kit = KitOf(part);

        await SaveKitAsync(
            kit,
            $$"""
            {"Affected":2,"SkippedRows":[],"Saved":[null,null],"Unsaved":[null,null],
             "States":["Unchanged","{{state}}"],"Deleted":[{{(deleted ? "1" : "")}}]}
            """,
            () =>
            {
                switch (edit)
                {
                    case "edit":
                        part.PartId = PartIdValue.Create(77);
                        break;
                    case "remove":
                        part.MarkRemoved();
                        break;
                    case "mark-added":
                        part.RowState = RowState.Added;
                        break;
                    case "edit-and-mark-added":
                        part.PartId = PartIdValue.Create(77);
                        part.RowState = RowState.Added;
                        break;
                    case "mark-unchanged":
                        part.MarkUnchanged();
                        break;
                    case "edit-then-mark-unchanged":
                        part.PartId = PartIdValue.Create(77);
                        part.MarkUnchanged();
                        break;
                }
            }
        );

        $"{StateText(part)} {(kit.KitParts.Contains(part) ? "in" : "out")}".Should().Be(expected);
    }

    /// <summary>
    /// サーバーが <c>Unsaved</c> で値を運ぶ行を、保存の結果から決める（kit の下に部品 2 つ。位置は kit が 0・部品が 1 と 2）
    /// </summary>
    /// <param name="sent">送ったときの状態（kit・部品 2 つの順の頭文字：U は更新・N は変更なし・R は削除の印）</param>
    /// <param name="after">保存の後の状態</param>
    /// <param name="deleted">保存が消した行の位置</param>
    /// <param name="skipped">フックが飛ばした操作（位置と操作の頭文字：D は削除・U は更新）</param>
    /// <param name="cascade">子へ広げる指定（S は保存・D は削除）</param>
    /// <param name="expected">値を運ぶ行の位置</param>
    [Theory(
        DisplayName = "リモートの保存: サーバーは、変更の残る行と、削除の印で送ったのに保存が残した行の値だけを別に運ぶ"
    )]
    // 書いた行の値は Saved が運ぶ
    [InlineData("UUN", "NNN", "", "", "SD", "")]
    // 親と一緒に消えた変更なしの行は運ばない（大きい削除で応答が膨らまない）
    [InlineData("RNN", "RNN", "012", "", "SD", "0")]
    [InlineData("RNU", "RNU", "012", "", "SD", "02")]
    [InlineData("RNN", "RNN", "0", "", "S", "0")]
    // フックが印を外して残した行と、その下の行を運ぶ（子へ広がらない保存は下を歩かない）
    [InlineData("RNU", "NNN", "", "", "SD", "012")]
    [InlineData("RNU", "NNN", "", "", "S", "012")]
    [InlineData("RNU", "NNU", "", "", "D", "02")]
    [InlineData("URN", "NNN", "", "", "SD", "1")]
    // 残した行の下で消えた行は、印があるときだけ運ぶ
    [InlineData("RNN", "NRN", "1", "", "SD", "012")]
    // 削除を飛ばした行の下は、一緒に消えるか、触られない
    [InlineData("RNN", "RNN", "12", "0D", "SD", "0")]
    [InlineData("RNN", "RNN", "", "0D", "S", "0")]
    [InlineData("RNN", "RNN", "02", "1D", "SD", "0")]
    // 飛ばした更新は削除ではないので、残した行の下に数える
    [InlineData("RNN", "UNN", "", "0U", "S", "012")]
    public void ReadUnsavedValues_CarriesRowsSavedLeavesOut(
        string sent,
        string after,
        string deleted,
        string skipped,
        string cascade,
        string expected
    )
    {
        var first = NewPart(10);
        var second = NewPart(11);
        var kit = KitOf(first, second);
        EntityBaseCore[] rows = [kit, first, second];
        Mark(sent);
        var graph = new RemoteGraphShape([kit], cascade.Contains('S'), cascade.Contains('D'));
        Mark(after);

        var values = RemoteEntityGraph.ReadUnsavedValues(
            graph,
            [.. deleted.Select(Position)],
            skipped.Length == 0
                ? []
                :
                [
                    new RemoteSkippedRow(
                        Position(skipped[0]),
                        skipped[1] == 'D' ? SaveOperation.Delete : SaveOperation.Update,
                        null
                    ),
                ]
        );

        string.Concat(Enumerable.Range(0, values.Count).Where(place => values[place] is not null))
            .Should()
            .Be(expected);

        static int Position(char text) => text - '0';

        void Mark(string states)
        {
            for (var place = 0; place < rows.Length; place++)
            {
                rows[place].RowState = states[place] switch
                {
                    'U' => RowState.Updated,
                    'R' => RowState.Removed,
                    _ => RowState.Unchanged,
                };
            }
        }
    }

    [Theory(
        DisplayName = "リモートの保存: 1 つの実体を 2 か所に持つグラフは、強いほうの状態と、送った値と違うほうの列の値になる"
    )]
    // 状態は Removed・Updated・Added・Unchanged の順に強い
    [InlineData("Unchanged", "Removed", "10 K1", "10 K1", "", "10 K1 Removed+ in")]
    [InlineData("Removed", "Updated", "10 K1", "10 K1", "", "10 K1 Removed+ in")]
    [InlineData("Added", "Updated", "10 K1", "10 K1", "", "10 K1 Updated+ in")]
    [InlineData("Unchanged", "Added", "10 K1", "10 K1", "", "10 K1 Added+ in")]
    // 列の値は、送った値と違うほう（列ごとに決める）
    [InlineData("Unchanged", "Unchanged", "77 K1", "10 K1", "", "77 K1 Unchanged in")]
    [InlineData("Unchanged", "Unchanged", "10 K1", "77 K1", "", "77 K1 Unchanged in")]
    [InlineData("Unchanged", "Updated", "77 K1", "10 K2", "", "77 K2 Updated+ in")]
    // 両方が違えば、状態を採ったほう。状態が同じなら先に並ぶほう
    [InlineData("Unchanged", "Updated", "77 K1", "88 K1", "", "88 K1 Updated+ in")]
    [InlineData("Unchanged", "Unchanged", "77 K1", "88 K1", "", "77 K1 Unchanged in")]
    // 片方だけが消えた行に載っても、両方の場所から外れる
    [InlineData("Unchanged", "Removed", "10 K1", "10 K1", "2", "10 K1 Removed out")]
    [InlineData("Removed", "Unchanged", "10 K1", "10 K1", "1", "10 K1 Removed out")]
    public async Task Save_SameRowTwice(
        string firstState,
        string secondState,
        string firstValues,
        string secondValues,
        string deleted,
        string expected
    )
    {
        var part = NewPart(10);
        // 変更のある実体を 2 か所に置くグラフは、送る前に断られる
        part.MarkUnchanged();
        var kit = KitOf(part, part);

        var result = await SaveKitAsync(
            kit,
            $$"""
            {"Affected":2,"SkippedRows":[],"Saved":[null,{{Values(firstValues)}},{{Values(
                secondValues
            )}}],"Unsaved":[null,null,null],
             "States":["Unchanged","{{firstState}}","{{secondState}}"],"Deleted":[{{deleted}}]}
            """,
            static () => { }
        );

        $"{part.PartId.Value} {part.KitCode!.Value} {StateText(part)} {(kit.KitParts.Contains(part) ? "in" : "out")}"
            .Should()
            .Be(expected);
        result.Deleted.Should().HaveCount(deleted.Length == 0 ? 0 : 1);

        static string Values(string text) =>
            $$"""{"PartId":{{text.Split(' ')[0]}},"KitCode":"{{text.Split(' ')[1]}}"}""";
    }

    [Theory(
        DisplayName = "リモートの保存: 削除が子へ広がらない保存では、消えた場所の下の行だけがそのまま残る（同じ実体のもう片方の場所の下は応答の状態になる）"
    )]
    [InlineData("deleted", 1, "Removed Updated")]
    [InlineData("deleted", 3, "Removed Updated")]
    [InlineData("skipped", 1, "Removed Updated")]
    [InlineData("skipped", 3, "Removed Updated")]
    // 根が消えれば、子にも孫にも触らない
    [InlineData("deleted", 0, "Unchanged Unchanged")]
    [InlineData("skipped", 0, "Unchanged Unchanged")]
    public async Task Save_OneOfTwoPlacesDeleted(string outcome, int position, string expected)
    {
        // フォルダ 1（更新）の下の 2 か所に同じフォルダ 2、その下にフォルダ 3：送る並びは 1・2・3・2・3
        var child = NewFolder(3, 2);
        var twice = NewFolder(2, 1, child);
        var root = NewFolder(1, null, twice, twice);
        root.MarkUpdated();
        var states = new[] { "Unchanged", "Unchanged", "Unchanged", "Unchanged", "Unchanged" };
        states[position] = "Removed";
        // 削除にならなかった場所の下を、サーバーのフックが書き換えた
        states[position == 1 ? 4 : 2] = "Updated";
        var skippedRows =
            outcome == "skipped" ? $$"""{"Position":{{position}},"Operation":"Delete"}""" : "";
        var body = $$"""
            {"Affected":1,"SkippedRows":[{{skippedRows}}],"Saved":[null,null,null,null,null],"Unsaved":[null,null,null,null,null],
             "States":[{{string.Join(",", states.Select(state => $"\"{state}\""))}}],"Deleted":[{{(
                outcome == "deleted" ? position.ToString(CultureInfo.InvariantCulture) : ""
            )}}]}
            """;
        var repository = new HttpFolderRemoteRepository(
            new HttpClient(new StubHandler(body))
            {
                BaseAddress = new Uri("http://localhost/quicker/"),
            }
        );

        await repository.SaveAsync(root, new SaveOptions { CascadeDelete = false }, Ct);

        $"{twice.RowState} {child.RowState}".Should().Be(expected);

        static FolderEntity NewFolder(int id, int? parentId, params FolderEntity[] children)
        {
            var folder = new FolderEntity
            {
                FolderId = FolderIdValue.Create(id),
                Name = NameValue.Create("local"),
                ParentId = parentId is { } parent ? FolderIdValue.Create(parent) : null,
                Folders = new List<FolderEntity>(children),
            };
            folder.MarkUnchanged();
            return folder;
        }
    }

    [Theory(
        DisplayName = "リモートの保存: 待つ間に byte[] の列の中身をその場で書き換えても、列を差し替えたときと同じに手元の値が残る"
    )]
    [InlineData("nothing", "070809", "Unchanged")]
    [InlineData("replace", "630203", "Updated")]
    [InlineData("rewrite-in-place", "630203", "Updated")]
    public async Task Save_BytesChangedWhileWaiting(string edit, string checksum, string state)
    {
        var document = new Bin.DocumentEntity
        {
            DocumentId = 1,
            Title = "local",
            Thumb = [1],
            Checksum = [1, 2, 3],
        };
        document.MarkAdded();
        const string Body = """
            {"Affected":1,"SkippedRows":[],"Saved":[{"DocumentId":1,"Title":"server","Checksum":"BwgJ"}],"Unsaved":[null],
             "States":["Unchanged"],"Deleted":[]}
            """;
        var repository = new Bin.HttpDocumentRemoteRepository(
            new HttpClient(
                new StubHandler(Body)
                {
                    WhileWaiting = () =>
                    {
                        switch (edit)
                        {
                            case "replace":
                                document.Checksum = [99, 2, 3];
                                break;
                            case "rewrite-in-place":
                                document.Checksum[0] = 99;
                                break;
                        }
                    },
                }
            )
            {
                BaseAddress = new Uri("http://localhost/quicker/"),
            }
        );

        await repository.SaveAsync(document, cancellationToken: Ct);

        document.Title.Should().Be("server");
        Convert.ToHexString(document.Checksum!).Should().Be(checksum);
        document.RowState.ToString().Should().Be(state);
    }

    /// <summary>更新で送るキットと、その部品</summary>
    private static KitEntity KitOf(params KitPartEntity[] parts)
    {
        var kit = new KitEntity
        {
            KitId = KitIdValue.Create(1),
            Code = CodeValue.Create("K1"),
            Name = NameValue.Create("local"),
            KitParts = new List<KitPartEntity>(parts),
        };
        kit.RowState = RowState.Updated;
        return kit;
    }

    private static async Task<SaveResult> SaveKitAsync(
        KitEntity kit,
        string body,
        Action whileWaiting
    )
    {
        var repository = new HttpKitRemoteRepository(
            new HttpClient(new StubHandler(body) { WhileWaiting = whileWaiting })
            {
                BaseAddress = new Uri("http://localhost/quicker/"),
            }
        );

        return await repository.SaveAsync(kit, SaveOptions.Default, Ct);
    }

    /// <summary>確定の口が付ける印（true＝残した・false＝消した・null＝まだ分からない）。消した行では、書いたかを読まない</summary>
    [Theory(DisplayName = "保存の確定: 前の印と、残したか・書いたかの組ごとに、行の印を決める")]
    [InlineData(null, false, false, false)]
    [InlineData(null, false, true, false)]
    [InlineData(null, true, false, true)]
    [InlineData(null, true, true, true)]
    [InlineData(false, false, false, false)]
    [InlineData(false, false, true, false)]
    [InlineData(false, true, false, false)]
    [InlineData(false, true, true, true)]
    [InlineData(true, false, false, false)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, false, true)]
    [InlineData(true, true, true, true)]
    public void SettleRow_DecidesTheMark(bool? before, bool isKept, bool isWritten, bool expected)
    {
        var kit = KitOf();
        kit.IsKeptBySave = before;

        GraphConsistency.SettleRow(kit, isKept, isWritten);

        kit.IsKeptBySave.Should().Be(expected);
    }

    /// <summary>行の状態（保存が消しも飛ばしもせずに残した行のうち、変更の残る行に <c>+</c> を付ける）</summary>
    private static string StateText(EntityBaseCore row) =>
        row.RowState + (row is { IsKeptBySave: true, HasChanges: true } ? "+" : "");

    [Theory(
        DisplayName = "リモートの保存: 待つ間に変えた行の「残した」の印は、次の保存が飛ばすか失敗しても・状態を代入しても残り、失敗した応答では付かない"
    )]
    [InlineData("save-skipped", "Updated+", "Updated+")]
    [InlineData("save-failed", "Updated+", "Updated+")]
    [InlineData("mark-updated", "Updated+", "Updated+")]
    [InlineData("first-save-failed", "Added", "Added")]
    [InlineData("first-save-refused", "Added", "Added")]
    public async Task Save_KeptMark_OutlastsSkippedAndFailedSaves(
        string next,
        string afterFirst,
        string afterNext
    )
    {
        const string Values = """{"KitId":1,"Code":"K1","Name":"server","RowVer":"CQo="}""";
        const string Written =
            $$"""{"Affected":1,"SkippedRows":[],"Saved":[{{Values}}],"Unsaved":[null],"States":["Unchanged"],"Deleted":[]}""";
        const string Skipped =
            $$"""{"Affected":0,"SkippedRows":[{"Position":0,"Operation":"Update"}],"Saved":[null],"Unsaved":[{{Values}}],"States":["Updated"],"Deleted":[]}""";
        var kit = new KitEntity
        {
            KitId = KitIdValue.Create(1),
            Code = CodeValue.Create("K1"),
            Name = NameValue.Create("local"),
        };
        kit.MarkAdded();

        await SaveAsync(
            next switch
            {
                "first-save-failed" => null,
                "first-save-refused" => """{"Affected":1,"SkippedRows":[]}""",
                _ => Written,
            },
            () => kit.Name = NameValue.Create("mine")
        );
        StateText(kit).Should().Be(afterFirst);

        switch (next)
        {
            case "save-skipped":
                await SaveAsync(Skipped, static () => { });
                break;
            case "save-failed":
                await SaveAsync(null, static () => { });
                break;
            case "mark-updated":
                kit.RowState = RowState.Updated;
                break;
        }

        StateText(kit).Should().Be(afterNext);

        // 本文が無ければ 500 を返す。失敗の例外は、ここでは見ない（ほかの行が見る）
        async Task SaveAsync(string? body, Action whileWaiting)
        {
            var handler = new StubHandler(body ?? "")
            {
                WhileWaiting = whileWaiting,
                Status = body is null ? HttpStatusCode.InternalServerError : HttpStatusCode.OK,
            };
            var repository = new HttpKitRemoteRepository(
                new HttpClient(handler) { BaseAddress = new Uri("http://localhost/quicker/") }
            );

            await Record.ExceptionAsync(() => repository.SaveAsync(kit, SaveOptions.Default, Ct));
            handler.Requests.Should().Be(1);
        }
    }

    [Theory(
        DisplayName = "リモートの挿入・更新: 応答を待つ間に変えた列は手元の値のまま、ほかの列は応答の値になる"
    )]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SingleRow_ChangedWhileWaiting_KeepsTheLocalValue(bool insert)
    {
        var gadget = NewGadget(1);
        var values = $$"""{"Name":"server","RowVer":"{{ValuesVersion}}"}""";
        var handler = new StubHandler($$"""{"Updated":true,"Values":{{values}}}""")
        {
            WhileWaiting = () => gadget.Name = NameValue.Create("mine"),
        };
        var repository = new HttpGadgetRemoteRepository(
            new HttpClient(handler) { BaseAddress = new Uri("http://localhost/quicker/") }
        );

        if (insert)
        {
            await repository.InsertAsync(gadget, Ct);
        }
        else
        {
            (await repository.UpdateAsync(gadget, cancellationToken: Ct)).Should().BeTrue();
        }

        gadget.Name.Value.Should().Be("mine");
        gadget.RowVer.Value.Should().Equal([0x09, 0x0A]);
        gadget.RowState.Should().Be(RowState.Added, "1 行の挿入・更新は RowState に触らない");
    }

    /// <summary>どの要求にも同じ本文を返す（受けた要求の数を数える）</summary>
    private sealed class StubHandler(string body) : HttpMessageHandler
    {
        /// <summary>受けた要求の数</summary>
        public int Requests { get; private set; }

        /// <summary>返す状態コード</summary>
        public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;

        /// <summary>要求を読み終えてから応答を返すまでの間に、呼び出し側がグラフにすること</summary>
        public Action WhileWaiting { get; init; } = static () => { };

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Requests++;

            if (request.Content is { } content)
            {
                await content.LoadIntoBufferAsync(cancellationToken);
            }

            WhileWaiting();

            return new HttpResponseMessage(Status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
        }
    }
}
