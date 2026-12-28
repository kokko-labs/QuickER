using AwesomeAssertions;
using QuickER.AI.Mock;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.AI.Mock.Dialog.MockDialogOp;
using static QuickER.Tests.AI.Mock.Dialog.MockDialogState;
using MockStrings = QuickER.AI.Mock.Resources.Strings;

namespace QuickER.Tests.AI.Mock.Dialog;

internal static partial class MockDialogRows
{
    /// <summary>会話の始め方</summary>
    private enum KnowledgeStart
    {
        /// <summary>新しいモックフォルダ</summary>
        New,

        /// <summary>既存のモックフォルダの再開</summary>
        Resume,
    }

    /// <summary>最初のターンの終わり方</summary>
    private enum KnowledgeEnd
    {
        /// <summary>成功</summary>
        Success,

        /// <summary>失敗（エラーつきの完了）</summary>
        Failure,

        /// <summary>中断（エラーなしの失敗の完了）</summary>
        Interruption,

        /// <summary>ツールを実行した後に送信が例外で終わる</summary>
        Exception,
    }

    /// <summary>フォルダに残った物（新規は最初のターンが保存した物・再開は開く前からある物）</summary>
    [Flags]
    private enum KnowledgeLeft
    {
        /// <summary>なし</summary>
        Nothing = 0,

        /// <summary>画面</summary>
        Screen = 1,

        /// <summary>共有 CSS</summary>
        Css = 2,

        /// <summary>画面と共有 CSS</summary>
        Both = Screen | Css,
    }

    /// <summary>共有 CSS を読むツールの名前（プロンプトが AI へ案内する）</summary>
    private const string ReadStylesheetTool = "get_stylesheet";

    /// <summary>
    /// 会話の始まりのプロンプトが、フォルダにあって AI がまだ知らない物（画面・共有 CSS）を全部伝えるか
    /// （始め方 × 最初のターンの終わり方 × 残った物の全部の組）
    /// </summary>
    /// <remarks>
    /// AI が知っている物は、成功したターンの会話の中で自分が保存した物だけ。成功で終わらなかった最初のターンは会話ごと
    /// 作り直すので、そのとき保存した物は知らない物に戻る。知らせ方は、画面はファイル名、共有 CSS は読むツールの名前で見る。
    /// </remarks>
    private static IEnumerable<ScenarioRow<MockDialogCase>> KnowledgeRows() =>
        from start in Enum.GetValues<KnowledgeStart>()
        from end in Enum.GetValues<KnowledgeEnd>()
        from left in Enum.GetValues<KnowledgeLeft>()
        select Row(
            $"knowledge-{start}-{end}-{left}".ToLowerInvariant(),
            $"会話の始め方 {start}・最初のターンの終わり方 {end}・フォルダに残った物 {left} のとき、始まりのプロンプトは AI の知らない画面と共有 CSS を全部伝える",
            [(Conversation, Converse)],
            h => RunKnowledge(h, start, end, left)
        );

    private static async Task RunKnowledge(
        MockDialogHarness h,
        KnowledgeStart start,
        KnowledgeEnd end,
        KnowledgeLeft left
    )
    {
        if (start is KnowledgeStart.Resume)
        {
            SeedKnowledge(h, left);
        }

        var vm = h.CreateApiKeyReady();
        vm.StartConversationCommand.Execute(null);

        if (start is KnowledgeStart.New)
        {
            h.Engine.ScriptedTurns.Enqueue(KnowledgeCalls(left));
        }

        h.Engine.HoldTurnCompletion = end is KnowledgeEnd.Failure or KnowledgeEnd.Interruption;
        h.Engine.ExceptionAfterTools =
            end is KnowledgeEnd.Exception ? new InvalidOperationException("接続が切れた") : null;
        await SendKnowledge(h, vm);

        if (h.Engine.HoldTurnCompletion)
        {
            h.Engine.FailHeldTurn(end is KnowledgeEnd.Failure ? "接続が切れた" : null);
        }

        h.Engine.HoldTurnCompletion = false;
        h.Engine.ExceptionAfterTools = null;

        vm.IsTurnInProgress.Should().BeFalse("最初のターンは終わっている");
        MockFolderStore
            .Open(h.MockFolder)
            .Manifest.Screens.Should()
            .HaveCount(left.HasFlag(KnowledgeLeft.Screen) ? 1 : 0);
        MockFolderStore
            .Open(h.MockFolder)
            .HasStylesheet.Should()
            .Be(left.HasFlag(KnowledgeLeft.Css));

        if (start is KnowledgeStart.Resume)
        {
            ExpectTold(h.Engine.SentPrompts[0], left);
        }
        else
        {
            h.Engine.SentPrompts[0]
                .Should()
                .NotContain(
                    MockStrings.Mock_ResumePromptIntro,
                    "空のフォルダの会話は、続きとしてでなく新規として始める"
                );
        }

        await SendKnowledge(h, vm);
        h.Engine.SentPrompts.Should().HaveCount(2);

        // 成功の後の送信は会話の続き（保存した物は会話の中にある）。始まりのプロンプトを送り直すのは成功で終わらなかったときだけ
        if (end is KnowledgeEnd.Success)
        {
            return;
        }

        ExpectTold(h.Engine.SentPrompts[1], left);

        if (left is KnowledgeLeft.Nothing)
        {
            h.Engine.SentPrompts[1]
                .Should()
                .Be(h.Engine.SentPrompts[0], "何も残っていなければ、同じ始まりをやり直す");
        }
    }

    /// <summary>プロンプトが、残った物を伝えているか</summary>
    private static void ExpectTold(string prompt, KnowledgeLeft left)
    {
        var told = new List<string>();

        if (left.HasFlag(KnowledgeLeft.Screen) && !prompt.Contains("OrderList.html"))
        {
            told.Add("ScreenIsUnknown：画面 OrderList.html を伝えていない");
        }

        if (left.HasFlag(KnowledgeLeft.Css) && !prompt.Contains(ReadStylesheetTool))
        {
            told.Add(
                $"StylesheetIsUnknown：共有 CSS を読むツール {ReadStylesheetTool} を伝えていない"
            );
        }

        told.Should().BeEmpty();
    }

    private static async Task SendKnowledge(MockDialogHarness h, MockGenerationDialogViewModel vm)
    {
        vm.UserInput = "要望";
        await vm.SendMessageCommand.ExecuteAsync(null);
    }

    /// <summary>既存のモックフォルダに残った物を作る</summary>
    private static void SeedKnowledge(MockDialogHarness h, KnowledgeLeft left)
    {
        var store = MockFolderStore.CreateNew(h.MockFolder, "受注管理", "# schema");

        if (left.HasFlag(KnowledgeLeft.Css))
        {
            store.SaveStylesheet("body{color:#111}", "css");
        }

        if (left.HasFlag(KnowledgeLeft.Screen))
        {
            store.SaveScreen(
                "OrderList.html",
                "注文一覧",
                "注文の一覧",
                MockDialogHarness.ValidHtml,
                [],
                "初版"
            );
        }
    }

    /// <summary>最初のターンのツールの呼び出し</summary>
    private static List<(string Tool, string Args)> KnowledgeCalls(KnowledgeLeft left)
    {
        var calls = new List<(string Tool, string Args)>();

        if (left.HasFlag(KnowledgeLeft.Css))
        {
            calls.Add(
                (MockFolderDesignTools.SaveStylesheetToolName, "{\"css\":\"body{color:#111}\"}")
            );
        }

        if (left.HasFlag(KnowledgeLeft.Screen))
        {
            calls.Add(
                (MockFolderDesignTools.SaveScreenToolName, MockDialogHarness.SaveScreenArgs())
            );
        }

        return calls;
    }
}
