using System.IO;
using AwesomeAssertions;
using QuickER.AI.Mock;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.AI.Mock.Dialog.MockDialogOp;
using static QuickER.Tests.AI.Mock.Dialog.MockDialogState;

namespace QuickER.Tests.AI.Mock.Dialog;

internal static partial class MockDialogRows
{
    /// <summary>設計書を書く入口</summary>
    private enum DesignDocWriter
    {
        /// <summary>画面の保存への追従</summary>
        Saved,

        /// <summary>画面の削除への追従</summary>
        Removed,

        /// <summary>設計書出力のボタン（確認に「はい」）</summary>
        Button,

        /// <summary>設計書出力のボタン（確認に「いいえ」）</summary>
        ButtonDeclined,
    }

    /// <summary>モックフォルダ直下の README.md の由来</summary>
    private enum DesignDocOrigin
    {
        /// <summary>無い</summary>
        None,

        /// <summary>QuickER が書いたまま</summary>
        Own,

        /// <summary>QuickER が書いた後、改行だけが CRLF に変わった物（git の変換）</summary>
        OwnCrLf,

        /// <summary>QuickER が書いた後に利用者が手で直した物</summary>
        Edited,

        /// <summary>利用者が置いた物</summary>
        User,

        /// <summary>記録の無い、今の設計書と同じ内容の物</summary>
        UnrecordedSame,
    }

    /// <summary>設計書を書く入口 × README.md の由来の全部の組</summary>
    private static IEnumerable<ScenarioRow<MockDialogCase>> DesignDocRows() =>
        [
            .. from writer in Enum.GetValues<DesignDocWriter>()
            from origin in Enum.GetValues<DesignDocOrigin>()
            select Row(
                $"designdoc-{writer}-{origin}".ToLowerInvariant(),
                $"設計書を書く入口 {writer}・README.md の由来 {origin}：追従は QuickER が書いたままの README.md だけを更新し、ボタンは手直しと利用者の物を確認してから置き換える",
                [
                    (
                        Conversation,
                        writer is DesignDocWriter.Saved or DesignDocWriter.Removed ? Screen : Export
                    ),
                ],
                h => RunDesignDoc(h, writer, origin)
            ),
            Row(
                "designdoc-exported-during-turn-keeps-both",
                "ターンの途中で設計書を出力しても、前後に保存した画面は mock.json に残り、設計書は後の保存に追従する",
                [(Turn, Export)],
                async h =>
                {
                    h.SeedMockFolder();
                    var vm = h.CreateApiKeyReady();
                    var engine = await h.StartHeldTurnAsync(vm);
                    vm.ExportDesignDocCommand.Execute(null);
                    engine.CompleteHeldTurn();
                    engine.HoldTurnCompletion = false;

                    await MockDialogHarness.SaveScreenViaEngine(vm, engine, "Detail.html", "詳細");

                    ExpectCurrentDesignDoc(h, "詳細");
                }
            ),
            Row(
                "designdoc-screen-saved-during-confirm-is-included",
                "置き換えの確認を出している間に保存された画面も、書く設計書に入る",
                [(Turn, Export)],
                async h =>
                {
                    h.SeedMockFolder();
                    File.WriteAllText(
                        Path.Combine(h.MockFolder, MockDesignDocExporter.FileName),
                        "# 利用者の README\n"
                    );
                    var vm = h.CreateApiKeyReady();
                    var engine = await h.StartHeldTurnAsync(vm);
                    h.Dialogs.OnConfirmWarning = () =>
                        engine
                            .RunToolInHeldTurn(
                                MockFolderDesignTools.SaveScreenToolName,
                                MockDialogHarness.SaveScreenArgs("Detail.html", "詳細")
                            )
                            .Success.Should()
                            .BeTrue();

                    vm.ExportDesignDocCommand.Execute(null);

                    ExpectCurrentDesignDoc(h, "詳細");
                    engine.CompleteHeldTurn();
                }
            ),
            Row(
                "designdoc-placed-after-check-is-kept",
                "設計書が無いと判定した後に利用者が置いた README.md は、上書きせず、記録もしない",
                [(Conversation, Export)],
                h =>
                {
                    h.SeedMockFolder();
                    var store = MockFolderStore.Open(h.MockFolder);
                    MockDesignDocFile
                        .Inspect(store, "# 設計書")
                        .Should()
                        .Be(MockDesignDocOrigin.Absent);
                    var readme = MockDesignDocFile.PathOf(store);
                    File.WriteAllText(readme, "# 利用者の README\n");

                    var act = () =>
                        MockDesignDocFile.Write(store, "# 設計書", MockDesignDocOrigin.Absent);

                    act.Should().Throw<IOException>();
                    File.ReadAllText(readme).Should().Be("# 利用者の README\n");
                    store.Manifest.DesignDocHash.Should().BeNull();
                    return Task.CompletedTask;
                }
            ),
        ];

    private static async Task RunDesignDoc(
        MockDialogHarness h,
        DesignDocWriter writer,
        DesignDocOrigin origin
    )
    {
        const string UserText = "# 利用者の README\n";
        var vm = h.Create();
        await h.SaveScreenOnClaudeCodeAsync(vm);
        await MockDialogHarness.SaveScreenViaEngine(vm, h.Engine, "Old.html", "前の画面");
        var readme = Path.Combine(h.MockFolder, MockDesignDocExporter.FileName);

        if (origin is DesignDocOrigin.Own or DesignDocOrigin.OwnCrLf or DesignDocOrigin.Edited)
        {
            vm.ExportDesignDocCommand.Execute(null);
        }

        if (origin is DesignDocOrigin.OwnCrLf)
        {
            File.WriteAllText(readme, File.ReadAllText(readme).ReplaceLineEndings("\r\n"));
        }

        if (origin is DesignDocOrigin.Edited)
        {
            File.AppendAllText(readme, UserText);
        }

        if (origin is DesignDocOrigin.User)
        {
            File.WriteAllText(readme, UserText);
        }

        if (origin is DesignDocOrigin.UnrecordedSame)
        {
            File.WriteAllText(
                readme,
                MockDesignDocExporter.Export(MockFolderStore.Open(h.MockFolder))
            );
        }

        var before = File.Exists(readme) ? File.ReadAllText(readme) : null;
        var confirmsBefore = Confirms(h);
        h.Dialogs.ConfirmResult = writer is not DesignDocWriter.ButtonDeclined;
        var usersText = origin is DesignDocOrigin.Edited or DesignDocOrigin.User;
        var statuses = new List<string>();
        vm.PropertyChanged += (_, _) => statuses.Add(vm.StatusMessage);
        var messagesBefore = vm.Messages.Count;

        if (writer is DesignDocWriter.Saved or DesignDocWriter.Removed)
        {
            var informationBefore = h.Dialogs.InformationMessages.Count;

            if (writer is DesignDocWriter.Saved)
            {
                await MockDialogHarness.SaveScreenViaEngine(vm, h.Engine, "New.html", "後の画面");
            }
            else
            {
                await MockDialogHarness.RunToolViaEngine(
                    vm,
                    h.Engine,
                    MockFolderDesignTools.RemoveScreenToolName,
                    new() { ["file"] = "Old.html" }
                );
            }

            Confirms(h).Should().Be(confirmsBefore, "追従は何も聞かない");
            h.Dialogs.InformationMessages.Count.Should().Be(informationBefore);
            vm.Messages.Skip(messagesBefore)
                .Count(m => m.Content.Contains(MockDesignDocExporter.FileName))
                .Should()
                .Be(
                    origin is DesignDocOrigin.Edited ? 1 : 0,
                    "手で直した設計書を更新しなかったことだけを、会話の欄で知らせる"
                );
            statuses
                .Should()
                .NotContain(
                    status => status.Contains(MockDesignDocExporter.FileName),
                    "状態の文へ出すと、直前の失敗の文を消す"
                );

            if (origin is DesignDocOrigin.Own or DesignDocOrigin.OwnCrLf)
            {
                ExpectCurrentDesignDoc(
                    h,
                    writer is DesignDocWriter.Saved ? "後の画面" : "注文一覧"
                );
            }
            else
            {
                (File.Exists(readme) ? File.ReadAllText(readme) : null)
                    .Should()
                    .Be(before, "追従は利用者の文を置き換えない");
            }

            return;
        }

        vm.ExportDesignDocCommand.Execute(null);
        Confirms(h)
            .Should()
            .Be(confirmsBefore + (usersText ? 1 : 0), "利用者の文がある時だけ 1 回確認する");

        if (usersText && writer is DesignDocWriter.ButtonDeclined)
        {
            File.ReadAllText(readme).Should().Be(before);
            return;
        }

        ExpectCurrentDesignDoc(h, "前の画面");

        // ボタンで書いた後は QuickER の物になり、次の保存に追従する
        await MockDialogHarness.SaveScreenViaEngine(vm, h.Engine, "New.html", "後の画面");
        ExpectCurrentDesignDoc(h, "後の画面");
    }

    private static int Confirms(MockDialogHarness h) =>
        h.Dialogs.ConfirmMessages.Count
        + h.Dialogs.WarningConfirmMessages.Count
        + h.Dialogs.WarningConfirmDetailsMessages.Count;

    /// <summary>README.md が今のモックフォルダの設計書と同じで、渡した画面の名前を含むか</summary>
    private static void ExpectCurrentDesignDoc(MockDialogHarness h, string screenName)
    {
        var content = File.ReadAllText(Path.Combine(h.MockFolder, MockDesignDocExporter.FileName));
        content.Should().Be(MockDesignDocExporter.Export(MockFolderStore.Open(h.MockFolder)));
        content.Should().Contain(screenName);
    }
}
