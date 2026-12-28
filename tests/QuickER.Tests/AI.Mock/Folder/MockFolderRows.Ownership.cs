using System.IO;
using AwesomeAssertions;
using QuickER.AI.Mock;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.AI.Mock.Folder.MockFolderHarness;

namespace QuickER.Tests.AI.Mock.Folder;

internal static partial class MockFolderRows
{
    /// <summary>AI のツールがモックフォルダへ書く物</summary>
    private enum OwnedFile
    {
        /// <summary>画面の HTML</summary>
        Screen,

        /// <summary>共有 CSS</summary>
        Css,
    }

    /// <summary>保存の前からある同名のファイルの由来</summary>
    private enum FileOrigin
    {
        /// <summary>無い</summary>
        None,

        /// <summary>QuickER が書いたまま</summary>
        Own,

        /// <summary>QuickER が書いた後に利用者が手で直した物</summary>
        Edited,

        /// <summary>利用者が置いた物</summary>
        User,

        /// <summary>利用者が置いた物で、保存する内容と同じ</summary>
        UserSame,
    }

    /// <summary>同時に走らせる変更の手</summary>
    private enum StoreChange
    {
        /// <summary>画面の保存</summary>
        SaveScreen,

        /// <summary>画面の削除</summary>
        RemoveScreen,

        /// <summary>共有 CSS の保存</summary>
        SaveStylesheet,

        /// <summary>スキーマの更新</summary>
        UpdateSourceSchema,

        /// <summary>設計書の記録（画面のスレッドから届く）</summary>
        RecordDesignDoc,
    }

    /// <summary>書く物 × 由来・失敗の後の残り物・保存の最中の割り込み</summary>
    /// <remarks>
    /// モックフォルダへ書くほかの物は、ダイアログの表の <c>designdoc-*</c>（設計書）と、この表の
    /// <c>create-new-keeps-foreign-manifest-written-after-check</c>（<c>mock.json</c>）が持つ
    /// （書く場所の全部と持ち主は <see cref="MockWriteSiteTests"/> が照合する）。
    /// </remarks>
    private static IEnumerable<ScenarioRow<MockFolderScenario>> Ownership() =>
        [
            .. from file in Enum.GetValues<OwnedFile>()
            from origin in Enum.GetValues<FileOrigin>()
            select Row(
                $"ownership-{file}-{origin}".ToLowerInvariant(),
                $"AI が {file} を保存するとき、同名のファイルの由来が {origin} なら、{(origin is FileOrigin.User ? "書かずに断り、理由を返す" : "保存する")}",
                MockFolderEntry.SessionTool,
                origin is FileOrigin.User ? MockFolderOutcome.Refused : MockFolderOutcome.Succeeds,
                h => RunOwnership(h, file, origin)
            ),
            .. Enum.GetValues<OwnedFile>()
                .Select(file =>
                    Row(
                        $"ownership-store-refuses-user-{file}".ToLowerInvariant(),
                        $"ストアは利用者が置いた {file} を上書きせず、ファイル名を名指しして断る",
                        file is OwnedFile.Screen
                            ? MockFolderEntry.SaveScreen
                            : MockFolderEntry.SaveStylesheet,
                        MockFolderOutcome.Refused,
                        h =>
                        {
                            h.CreateNew();
                            h.PlaceUserFile(NameOf(file), UserContent(file));

                            var act = () => SaveOwned(h, file, NewContent(file));

                            act.Should()
                                .Throw<InvalidOperationException>("利用者の物を上書きしない")
                                .Which.Message.Should()
                                .Contain(NameOf(file));
                        }
                    )
                ),
            .. Enum.GetValues<OwnedFile>()
                .Select(file =>
                    Row(
                        $"ownership-failed-first-save-{file}-can-be-retried".ToLowerInvariant(),
                        $"最初の {file} の保存が mock.json の書き込みで失敗したら、書いたファイルを残さず、違う内容でやり直せる（残すと、次の保存が自分の残り物を利用者の物と見て断る）",
                        file is OwnedFile.Screen
                            ? MockFolderEntry.SaveScreen
                            : MockFolderEntry.SaveStylesheet,
                        MockFolderOutcome.IoFailure,
                        h =>
                        {
                            h.CreateNew();

                            using (h.ManifestReadOnly())
                            {
                                var act = () => SaveOwned(h, file, NewContent(file));
                                act.Should().Throw<Exception>();
                            }

                            File.Exists(Path.Combine(h.Folder, NameOf(file)))
                                .Should()
                                .BeFalse("失敗した最初の保存は残り物を残さない");

                            SaveOwned(h, file, UserContent(file));

                            File.ReadAllText(Path.Combine(h.Folder, NameOf(file)))
                                .Should()
                                .Be(UserContent(file));
                        }
                    )
                ),
            .. Enum.GetValues<OwnedFile>()
                .Select(file =>
                    Row(
                        $"ownership-{file}-placed-during-save".ToLowerInvariant(),
                        $"保存を始めた後に利用者が置いた同名の {file} も上書きしない",
                        file is OwnedFile.Screen
                            ? MockFolderEntry.SaveScreen
                            : MockFolderEntry.SaveStylesheet,
                        MockFolderOutcome.Refused,
                        h =>
                        {
                            h.CreateNew();
                            h.OnClock = () => h.PlaceUserFile(NameOf(file), UserContent(file));

                            var act = () => SaveOwned(h, file, NewContent(file));

                            act.Should().Throw<Exception>("利用者の物を上書きしない");
                            h.OnClock.Should().BeNull("保存の途中で割り込んだ");
                        }
                    )
                ),
            .. Enum.GetValues<OwnedFile>()
                .Select(file =>
                    Row(
                        $"ownership-failed-first-save-{file}-keeps-replacement".ToLowerInvariant(),
                        $"最初の {file} の保存が mock.json の書き込みで失敗しても、書いた後に利用者が中身を変えていれば消さない",
                        file is OwnedFile.Screen
                            ? MockFolderEntry.SaveScreen
                            : MockFolderEntry.SaveStylesheet,
                        MockFolderOutcome.IoFailure,
                        h =>
                        {
                            h.CreateNew();
                            h.Store.BeforeFirstWriteCommit = () =>
                                h.PlaceUserFile(NameOf(file), UserContent(file));

                            using (h.ManifestReadOnly())
                            {
                                var act = () => SaveOwned(h, file, NewContent(file));
                                act.Should().Throw<Exception>();
                            }

                            File.ReadAllText(Path.Combine(h.Folder, NameOf(file)))
                                .Should()
                                .Be(UserContent(file));
                        }
                    )
                ),
            .. Enum.GetValues<OwnedFile>()
                .Select(file =>
                    Row(
                        $"ownership-failed-first-save-over-same-{file}-keeps-it".ToLowerInvariant(),
                        $"利用者が置いた同じ内容の {file} への最初の保存が mock.json の書き込みで失敗しても、利用者のファイルを消さない",
                        file is OwnedFile.Screen
                            ? MockFolderEntry.SaveScreen
                            : MockFolderEntry.SaveStylesheet,
                        MockFolderOutcome.IoFailure,
                        h =>
                        {
                            h.CreateNew();
                            h.PlaceUserFile(NameOf(file), NewContent(file));

                            using (h.ManifestReadOnly())
                            {
                                var act = () => SaveOwned(h, file, NewContent(file));
                                act.Should().Throw<Exception>();
                            }

                            File.Exists(Path.Combine(h.Folder, NameOf(file))).Should().BeTrue();
                        }
                    )
                ),
            Row(
                "ownership-css-in-folder-without-record-is-adopted",
                "共有 CSS の記録の無い mock.json のフォルダでは、開いたときにある style.css をモックの物とみなして直せる",
                MockFolderEntry.SaveStylesheet,
                MockFolderOutcome.Succeeds,
                h =>
                {
                    h.WriteManifestByHand(
                        "{ \"version\": 1, \"title\": \"\", \"screens\": [], \"transitions\": [], \"revisions\": [] }"
                    );
                    h.EditByHand(MockManifest.StylesheetFileName, UserContent(OwnedFile.Css));
                    h.OpenStore();

                    SaveOwned(h, OwnedFile.Css, NewContent(OwnedFile.Css));

                    File.ReadAllText(Path.Combine(h.Folder, MockManifest.StylesheetFileName))
                        .Should()
                        .Be(NewContent(OwnedFile.Css));
                }
            ),
            Row(
                "ownership-css-placed-after-open-without-record-is-refused",
                "共有 CSS の記録の無い mock.json のフォルダを開いた後に利用者が置いた style.css は、上書きせずに断る",
                MockFolderEntry.SaveStylesheet,
                MockFolderOutcome.Refused,
                h =>
                {
                    h.WriteManifestByHand(
                        "{ \"version\": 1, \"title\": \"\", \"screens\": [], \"transitions\": [], \"revisions\": [] }"
                    );
                    h.OpenStore();
                    h.PlaceUserFile(MockManifest.StylesheetFileName, UserContent(OwnedFile.Css));

                    var act = () => SaveOwned(h, OwnedFile.Css, NewContent(OwnedFile.Css));

                    act.Should().Throw<InvalidOperationException>("利用者の物を上書きしない");
                }
            ),
            .. Enum.GetValues<OwnedFile>()
                .Select(file =>
                    Row(
                        $"ownership-failed-first-save-{file}-undeletable-keeps-original-error".ToLowerInvariant(),
                        $"最初の {file} の保存が失敗し、書いたファイルも消せないときは、元の失敗をそのまま伝え、同じ内容でやり直せる",
                        file is OwnedFile.Screen
                            ? MockFolderEntry.SaveScreen
                            : MockFolderEntry.SaveStylesheet,
                        MockFolderOutcome.IoFailure,
                        h =>
                        {
                            // 組の見張りは残り物を許さないので、ストアを直に呼ぶ
                            var store = MockFolderStore.CreateNew(h.Folder, "受注管理", "");
                            var path = Path.Combine(h.Folder, NameOf(file));
                            FileStream? held = null;
                            store.BeforeFirstWriteCommit = () =>
                            {
                                held = new FileStream(
                                    path,
                                    FileMode.Open,
                                    FileAccess.Read,
                                    FileShare.Read
                                );
                                throw new TimeoutException("元の失敗");
                            };

                            var act = () => SaveDirectly(store, file, NewContent(file));

                            act.Should().Throw<TimeoutException>("片付けの失敗で隠さない");
                            held.Should().NotBeNull();
                            held!.Dispose();
                            store.BeforeFirstWriteCommit = null;
                            File.Exists(path).Should().BeTrue("掴まれていて消せなかった");

                            SaveDirectly(store, file, NewContent(file));
                        }
                    )
                ),
            Row(
                "save-screen-with-other-screen-held-saves-without-its-warning",
                "ほかの画面の HTML を別のプロセスが掴んでいる間の保存は、警告を作れないだけで成功する",
                MockFolderEntry.SaveScreen,
                MockFolderOutcome.Succeeds,
                h =>
                {
                    const string Script = "<script>const items = [];</script>";
                    var store = MockFolderStore.CreateNew(h.Folder, "受注管理", "");
                    store.SaveScreen("A.html", "A", "", ScreenHtml(Script), None, "準備");

                    using (
                        new FileStream(
                            Path.Combine(h.Folder, "A.html"),
                            FileMode.Open,
                            FileAccess.Read,
                            FileShare.None
                        )
                    )
                    {
                        store
                            .SaveScreen("B.html", "B", "", ScreenHtml(Script), None, "保存")
                            .Should()
                            .NotContain(warning => warning.Contains("'items'"));
                    }

                    store
                        .SaveScreen("B.html", "B", "", ScreenHtml(Script), None, "保存")
                        .Should()
                        .Contain(warning => warning.Contains("'items'"));
                }
            ),
            .. from first in Enum.GetValues<StoreChange>()
            // スキーマの更新と設計書の記録は時計を読まないので、割り込む場所が無い（割り込む側では全部の手と組む）
            where first is not (StoreChange.UpdateSourceSchema or StoreChange.RecordDesignDoc)
            from second in Enum.GetValues<StoreChange>()
            select RowAsync(
                $"concurrent-{first}-{second}".ToLowerInvariant(),
                $"{first} の途中で別のスレッドが {second} を流しても、どちらの変更も mock.json とメモリに残る",
                MockFolderEntry.SaveScreen,
                MockFolderOutcome.Succeeds,
                h => RunConcurrent(h, first, second)
            ),
            .. Enum.GetValues<OwnedFile>()
                .Select(file =>
                    RowAsync(
                        $"concurrent-read-{file}-waits-for-change".ToLowerInvariant(),
                        $"画面の保存の途中で別のスレッドが {file} を読むと、保存が終わるまで待つ（読むために開いている間に、別の手がそのファイルを消す・置き換えることも起きない）",
                        MockFolderEntry.Read,
                        MockFolderOutcome.Succeeds,
                        async h =>
                        {
                            // 割り込みが見届けた時点で終わっていれば、変更と重なって読んだ印
                            Task? read = null;
                            bool? overlapped = null;
                            string? content = null;
                            MockFolderStore? store = null;
                            var armed = false;
                            store = MockFolderStore.CreateNew(
                                h.Folder,
                                "受注管理",
                                "",
                                () =>
                                {
                                    if (armed)
                                    {
                                        armed = false;
                                        read = Interrupt(() =>
                                            content =
                                                file is OwnedFile.Screen
                                                    ? store!.GetScreenHtml(NameOf(file))
                                                    : store!.GetStylesheet()
                                        );
                                        overlapped = read.IsCompleted;
                                    }

                                    return FixedNow;
                                }
                            );
                            SaveDirectly(store, file, NewContent(file));

                            armed = true;
                            store.SaveScreen("A.html", "A", "", ScreenHtml("a"), None, "保存");

                            overlapped.Should().BeFalse("読み取りも変更と直列に流す");
                            await read!.WaitAsync(
                                TimeSpan.FromSeconds(30),
                                TestContext.Current.CancellationToken
                            );
                            content.Should().Be(NewContent(file));
                        }
                    )
                ),
        ];

    private static string NameOf(OwnedFile file) =>
        file is OwnedFile.Screen ? "New.html" : MockManifest.StylesheetFileName;

    private static string NewContent(OwnedFile file) =>
        file is OwnedFile.Screen ? ScreenHtml("<h1>AI</h1>") : "body{color:#111}";

    private static string UserContent(OwnedFile file) =>
        file is OwnedFile.Screen ? ScreenHtml("<h1>利用者</h1>") : "body{color:#222}";

    private static void SaveOwned(MockFolderHarness h, OwnedFile file, string content)
    {
        if (file is OwnedFile.Screen)
        {
            h.SaveScreen(NameOf(file), "新しい画面", "説明", content, None, "保存");
        }
        else
        {
            h.SaveStylesheet(content, "保存");
        }
    }

    private static void SaveDirectly(MockFolderStore store, OwnedFile file, string content)
    {
        if (file is OwnedFile.Screen)
        {
            store.SaveScreen(NameOf(file), "新しい画面", "説明", content, None, "保存");
        }
        else
        {
            store.SaveStylesheet(content, "保存");
        }
    }

    private static void RunOwnership(MockFolderHarness h, OwnedFile file, FileOrigin origin)
    {
        h.CreateNew();
        h.CreateSession();
        var path = Path.Combine(h.Folder, NameOf(file));

        if (origin is FileOrigin.Own or FileOrigin.Edited)
        {
            SaveOwned(h, file, ScreenHtml("<h1>前</h1>"));
        }

        if (origin is FileOrigin.Edited)
        {
            h.EditByHand(NameOf(file), UserContent(file));
        }

        if (origin is FileOrigin.User or FileOrigin.UserSame)
        {
            h.PlaceUserFile(
                NameOf(file),
                origin is FileOrigin.User ? UserContent(file) : NewContent(file)
            );
        }

        var (result, success) =
            file is OwnedFile.Screen
                ? h.Execute(
                    MockFolderDesignTools.SaveScreenToolName,
                    SaveScreenArgs(NameOf(file), "新しい画面", NewContent(file))
                )
                : h.Execute(
                    MockFolderDesignTools.SaveStylesheetToolName,
                    System.Text.Json.JsonSerializer.Serialize(new { css = NewContent(file) })
                );

        if (origin is FileOrigin.User)
        {
            File.ReadAllText(path).Should().Be(UserContent(file), "利用者の物を上書きしない");
            success.Should().BeFalse();
            result.Should().Contain(NameOf(file), "どのファイルのために断ったかを AI へ返す");
            h.Reopen().Screens.Should().BeEmpty();
            return;
        }

        success.Should().BeTrue(result);
        File.ReadAllText(path).Should().Be(NewContent(file));
    }

    /// <summary>
    /// 変更を専用のスレッドで流し、終わるか、ほかの手を待って止まるまで見届ける（返すのは変更の終わり）
    /// </summary>
    /// <remarks>
    /// 時間だけで見切ると、混んだ機械では割り込みが最初の手の後に流れ、変更を失う形が起きないまま緑になる。
    /// スレッドプールに載せないのも同じ理由（空きを待つ間に最初の手が進む）。
    /// </remarks>
    private static Task Interrupt(Action change)
    {
        var completion = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var thread = new Thread(() =>
        {
            try
            {
                change();
                completion.SetResult();
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        })
        {
            IsBackground = true,
        };
        thread.Start();

        var limit = System.Diagnostics.Stopwatch.StartNew();
        var blocked = 0;

        while (blocked < 20 && limit.Elapsed < TimeSpan.FromSeconds(30))
        {
            if (thread.Join(TimeSpan.FromMilliseconds(10)))
            {
                break;
            }

            // ファイルの読み書きの短い待ちと分けるため、続けて止まっているときだけ「待っている」とみなす
            blocked = thread.ThreadState.HasFlag(ThreadState.WaitSleepJoin) ? blocked + 1 : 0;
        }

        return completion.Task;
    }

    private static async Task RunConcurrent(
        MockFolderHarness h,
        StoreChange first,
        StoreChange second
    )
    {
        // 組の見張りは 1 手ずつの前後を比べるので、同時に走る手はストアを直に呼ぶ
        Task? interruption = null;
        MockFolderStore? store = null;
        var armed = false;
        store = MockFolderStore.CreateNew(
            h.Folder,
            "受注管理",
            "# schema",
            () =>
            {
                if (armed)
                {
                    armed = false;
                    // 直列にするストアでは、割り込みは最初の手を待って止まる。見届けたら最初の手を進める
                    interruption = Interrupt(() => Apply(store!, second, "Second"));
                }

                return FixedNow;
            }
        );

        foreach (var file in new[] { "FirstOld.html", "SecondOld.html" })
        {
            store.SaveScreen(file, file, "", ScreenHtml("<h1>前</h1>"), None, "準備");
        }

        armed = true;
        Apply(store, first, "First");
        interruption.Should().NotBeNull("最初の手の途中で割り込む");
        await interruption!.WaitAsync(
            TimeSpan.FromSeconds(30),
            TestContext.Current.CancellationToken
        );

        var disk = MockFolderStore.Open(h.Folder).Manifest;
        var lost = new[] { (first, "First"), (second, "Second") }
            .Where(change => !IsApplied(disk, change.Item1, change.Item2))
            .Select(change => $"{change.Item2} の {change.Item1}")
            .ToList();
        lost.Should().BeEmpty("同時に走った変更を失わない");
        System
            .Text.Json.JsonSerializer.Serialize(store.Manifest)
            .Should()
            .Be(System.Text.Json.JsonSerializer.Serialize(disk));
        Directory
            .EnumerateFiles(h.Folder, "*.html")
            .Select(Path.GetFileName)
            .Should()
            .BeEquivalentTo(disk.Screens.Select(screen => screen.File));
    }

    private static void Apply(MockFolderStore store, StoreChange change, string who)
    {
        switch (change)
        {
            case StoreChange.SaveScreen:
                store.SaveScreen($"{who}.html", who, "", ScreenHtml(who), None, $"{who} 画面");
                break;
            case StoreChange.RemoveScreen:
                store.RemoveScreen($"{who}Old.html");
                break;
            case StoreChange.SaveStylesheet:
                store.SaveStylesheet($".{who}{{}}", $"{who} CSS");
                break;
            case StoreChange.RecordDesignDoc:
                store.RecordDesignDoc(who);
                break;
            default:
                store.UpdateSourceSchema($"# {who}");
                break;
        }
    }

    private static bool IsApplied(MockManifest manifest, StoreChange change, string who) =>
        change switch
        {
            StoreChange.SaveScreen => manifest.Screens.Any(s => s.File == $"{who}.html")
                && manifest.Revisions.Any(r => r.Note == $"{who} 画面"),
            StoreChange.RemoveScreen => manifest.Screens.All(s => s.File != $"{who}Old.html"),
            StoreChange.SaveStylesheet => manifest.Revisions.Any(r => r.Note == $"{who} CSS"),
            StoreChange.RecordDesignDoc => manifest.DesignDocHash == who,
            _ => manifest.SourceSchema == $"# {who}",
        };
}
