using System.IO;
using System.Reflection;
using AwesomeAssertions;
using QuickER.AI;
using QuickER.AI.UI;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.AI.UI.ConnectionArea;
using static QuickER.Tests.AI.UI.ConnectionOp;

namespace QuickER.Tests.AI.UI;

/// <summary>設定ファイルの欄 1 つの宣言（ファイルの読み書き・画面の読み書き・試す値）</summary>
/// <param name="Path">型の上の場所（<c>節.欄</c>。<see cref="AiSettings"/> から数えた一覧と 2 方向に照合する）</param>
/// <param name="Id">行の Id に使う名前</param>
/// <param name="Area">触る面</param>
/// <param name="Kind">その欄を画面に持つダイアログ（共有の欄は内蔵チャットを代表にする）</param>
/// <param name="First">ファイルに置く値（既定と違う値）</param>
/// <param name="Second"><paramref name="First"/> と違う、もう 1 つの値</param>
/// <param name="Read">ファイルの値を読む</param>
/// <param name="Write">ファイルの値を書く</param>
/// <param name="Get">画面の値を読む</param>
/// <param name="Set">画面の値を変える</param>
internal sealed record SettingsField(
    string Path,
    string Id,
    ConnectionArea Area,
    AiDialogKind Kind,
    string First,
    string Second,
    Func<AiSettings, string?> Read,
    Action<AiSettings, string> Write,
    Func<ChatConnectionSettingsViewModel, string> Get,
    Action<ChatConnectionSettingsViewModel, string> Set
)
{
    /// <summary>2 つのダイアログが同じ節を持つ欄か</summary>
    public bool IsShared { get; init; }

    /// <summary>利用者が文字を打つ欄か（空・空白・前後の空白を試す）</summary>
    public bool IsText { get; init; }

    /// <summary>組で書く相手の欄の場所（無ければ null）</summary>
    public string? WrittenWith { get; init; }

    /// <summary><paramref name="value"/> と違う、試す値</summary>
    public string Other(string value) => value == First ? Second : First;
}

internal static partial class ConnectionSettingsRows
{
    /// <summary>行の失敗の文に出る理由</summary>
    internal static class FieldReasons
    {
        /// <summary>変えていない欄がファイルの値のまま残る</summary>
        public const string Untouched = "利用者が変えていない欄は、ファイルの値のまま残る";

        /// <summary>変えた欄がファイルに入る</summary>
        public const string Changed = "利用者が変えた欄は、ファイルに入る";

        /// <summary>空にした欄が空で開く</summary>
        public const string EmptyIsKept = "空にした欄は、開き直しても空のまま";

        /// <summary>読み込む前の保存は何も書かない</summary>
        public const string NotLoaded = "読み込む前の保存は、設定ファイルに何も書かない";
    }

    /// <summary>設定ファイルに保存する欄の宣言</summary>
    internal static IReadOnlyList<SettingsField> SettingsFields { get; } =
    [
        .. UiFields(nameof(AiSettings.ChatUi), "chat", AiDialogKind.AiChat),
        .. UiFields(nameof(AiSettings.MockUi), "mock", AiDialogKind.MockGeneration),
        new(
            "CodexAppServer.ModelProvider",
            "codex-provider",
            Codex,
            AiDialogKind.AiChat,
            "provider-a",
            "provider-b",
            s => s.CodexAppServer.ModelProvider,
            (s, v) => s.CodexAppServer.ModelProvider = v,
            vm => vm.CodexModelProvider,
            (vm, v) => vm.CodexModelProvider = v
        )
        {
            IsShared = true,
            WrittenWith = "CodexAppServer.Model",
        },
        new(
            "CodexAppServer.Model",
            "codex-model",
            Codex,
            AiDialogKind.AiChat,
            "codex-1",
            "codex-2",
            s => s.CodexAppServer.Model,
            (s, v) => s.CodexAppServer.Model = v,
            vm => vm.CodexModel,
            (vm, v) => vm.CodexModel = v
        )
        {
            IsShared = true,
            IsText = true,
            WrittenWith = "CodexAppServer.ModelProvider",
        },
        new(
            "ClaudeCode.Model",
            "claude-code-model",
            ClaudeCode,
            AiDialogKind.AiChat,
            "claude-1",
            "claude-2",
            s => s.ClaudeCode.Model,
            (s, v) => s.ClaudeCode.Model = v,
            vm => vm.ClaudeCodeModel,
            (vm, v) => vm.ClaudeCodeModel = v
        )
        {
            IsShared = true,
            IsText = true,
        },
        new(
            "Copilot.Model",
            "copilot-model",
            Copilot,
            AiDialogKind.AiChat,
            "copilot-1",
            "copilot-2",
            s => s.Copilot.Model,
            (s, v) => s.Copilot.Model = v,
            vm => vm.CopilotModel,
            (vm, v) => vm.CopilotModel = v
        )
        {
            IsShared = true,
            IsText = true,
        },
    ];

    /// <summary>閉じるときの保存の対象でない節と理由</summary>
    internal static IReadOnlyDictionary<string, string> SectionsNotSavedOnClose { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [nameof(AiSettings.ApiModelHistory)] = HistoryReason,
            [nameof(AiSettings.CodexModelHistory)] = HistoryReason,
            [nameof(AiSettings.CopilotModelHistory)] = HistoryReason,
        };

    private const string HistoryReason =
        "モデルの履歴は、ターンの成功と × の操作のたびに読み直して 1 件だけ足し引きする（閉じるときの保存は触らない）";

    /// <summary><see cref="AiSettings"/> の型から数えた、保存される欄の場所</summary>
    internal static IEnumerable<string> SettingsPathsFromType() =>
        typeof(AiSettings)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(section => !SectionsNotSavedOnClose.ContainsKey(section.Name))
            .SelectMany(section =>
                section
                    .PropertyType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(field => field.CanWrite)
                    .Select(field => $"{section.Name}.{field.Name}")
            );

    /// <summary>ダイアログごとの節の欄</summary>
    private static IEnumerable<SettingsField> UiFields(
        string section,
        string prefix,
        AiDialogKind kind
    ) =>
        [
            new(
                $"{section}.{nameof(ChatUiSettings.LastBackend)}",
                $"{prefix}-backend",
                Common,
                kind,
                nameof(ErChatBackendKind.Codex),
                nameof(ErChatBackendKind.ClaudeCode),
                s => s.UiFor(kind).LastBackend,
                (s, v) => s.UiFor(kind).LastBackend = v,
                vm => vm.SelectedBackend.ToString(),
                (vm, v) => vm.SelectedBackend = Enum.Parse<ErChatBackendKind>(v)
            ),
            new(
                $"{section}.{nameof(ChatUiSettings.ApiProvider)}",
                $"{prefix}-api-provider",
                ApiKey,
                kind,
                nameof(AiProvider.LocalLlm),
                nameof(AiProvider.Claude),
                s => s.UiFor(kind).ApiProvider,
                (s, v) => s.UiFor(kind).ApiProvider = v,
                vm => vm.ApiProvider.ToString(),
                (vm, v) => vm.ApiProvider = Enum.Parse<AiProvider>(v)
            ),
            new(
                $"{section}.{nameof(ChatUiSettings.EndpointOverride)}",
                $"{prefix}-endpoint",
                ApiKey,
                kind,
                "http://127.0.0.1:1111/v1",
                "http://127.0.0.1:2222/v1",
                s => s.UiFor(kind).EndpointOverride,
                (s, v) => s.UiFor(kind).EndpointOverride = v,
                vm => vm.EndpointOverride,
                (vm, v) => vm.EndpointOverride = v
            )
            {
                IsText = true,
            },
            new(
                $"{section}.{nameof(ChatUiSettings.ShowAssistantMarkdown)}",
                $"{prefix}-markdown",
                Common,
                kind,
                bool.FalseString,
                bool.TrueString,
                s => s.UiFor(kind).ShowAssistantMarkdown.ToString(),
                (s, v) => s.UiFor(kind).ShowAssistantMarkdown = bool.Parse(v),
                vm => vm.ShowAssistantMarkdown.ToString(),
                (vm, v) => vm.ShowAssistantMarkdown = bool.Parse(v)
            ),
        ];

    /// <summary>欄 × 起きごとの行と、欄の宣言に収まらない保存の行</summary>
    private static IEnumerable<ScenarioRow<ConnectionSettingsCase>> FieldRows() =>
        [
            .. SettingsFields.SelectMany(FieldRowsOf),
            Row(
                "field-codex-config-unreadable-keeps-saved-provider",
                "config.toml が読めないまま閉じても、保存済みの Codex のプロバイダーとモデルが残る",
                [(Codex, Load), (Codex, Save)],
                h =>
                {
                    SeedAll(h);
                    h.CodexConfig = () => new CodexConfigToml();
                    var vm = Open(h, AiDialogKind.AiChat);
                    vm.CodexModelProvider.Should().Be("openai", "候補に無いので既定を出す");

                    h.SaveSettings(vm);

                    AssertOnlyChanged(h, SeededValues(), []);
                }
            ),
            Row(
                "field-codex-pair-is-written-together",
                "Codex のプロバイダーかモデルの片方を変えると、画面に出ている組がファイルに入る",
                [(Codex, Change), (Codex, Save)],
                h =>
                {
                    foreach (var field in SettingsFields.Where(f => f.WrittenWith is not null))
                    {
                        SeedAll(h);
                        var vm = Open(h, field.Kind);
                        WriteDirectly(h, "CodexAppServer.ModelProvider", "openai");
                        WriteDirectly(h, "CodexAppServer.Model", "codex-elsewhere");

                        field.Set(vm, field.Second);
                        h.SaveSettings(vm);

                        var saved = h.Store().Load().CodexAppServer;
                        (saved.ModelProvider, saved.Model)
                            .Should()
                            .Be((vm.CodexModelProvider, vm.CodexModel), FieldReasons.Changed);
                    }
                }
            ),
            Row(
                "field-codex-model-unset-shows-default-after-history-saved",
                "Codex のモデルが未設定なら既定のモデルを出し、履歴の保存の後も未設定のまま",
                [(Codex, Load), (ApiKey, ConnectionOp.Record)],
                h =>
                {
                    var vm = Open(h, AiDialogKind.AiChat);
                    vm.CodexModel.Should().Be(AiModelCatalog.DefaultOpenAiModel);
                    vm.ApiModel = "custom-model";
                    vm.RecordSuccessfulModel();
                    File.Exists(h.SettingsPath).Should().BeTrue("履歴の保存が設定の全体を書く");

                    Open(h, AiDialogKind.AiChat)
                        .CodexModel.Should()
                        .Be(AiModelCatalog.DefaultOpenAiModel);
                }
            ),
            Row(
                "field-save-before-load-writes-nothing",
                "設定を読み込む前の保存は、設定ファイルに何も書かない",
                [(Common, Save)],
                h =>
                {
                    SeedAll(h);
                    var vm = h.Create();

                    h.SaveSettings(vm);

                    SnapshotOf(h).Should().Equal(SeededValues(), FieldReasons.NotLoaded);
                }
            ),
            Row(
                "field-unknown-keys-in-sections-survive",
                "節の中の知らないキーは、同じ節の欄を変えて保存しても残る",
                [(Common, Save), (Codex, Save), (ClaudeCode, Save), (Copilot, Save)],
                h =>
                {
                    SeedAll(h);
                    var json = System.Text.Json.Nodes.JsonNode.Parse(
                        File.ReadAllText(h.SettingsPath)
                    )!;
                    string[] sections = ["chatUi", "codexAppServer", "claudeCode", "copilot"];

                    foreach (var section in sections)
                    {
                        json[section]!["futureKey"] = "kept";
                    }

                    File.WriteAllText(h.SettingsPath, json.ToJsonString());
                    var vm = Open(h, AiDialogKind.AiChat);

                    foreach (var field in SettingsFields.Where(f => f.Kind == AiDialogKind.AiChat))
                    {
                        field.Set(vm, field.Second);
                    }

                    h.SaveSettings(vm);

                    var saved = System.Text.Json.Nodes.JsonNode.Parse(
                        File.ReadAllText(h.SettingsPath)
                    )!;

                    foreach (var section in sections)
                    {
                        ((string?)saved[section]!["futureKey"]).Should().Be("kept", section);
                    }
                }
            ),
        ];

    /// <summary>1 つの欄の、起きごとごとの行</summary>
    private static IEnumerable<ScenarioRow<ConnectionSettingsCase>> FieldRowsOf(SettingsField field)
    {
        ScenarioRow<ConnectionSettingsCase> At(
            string occasion,
            string description,
            Action<ConnectionSettingsHarness> body
        ) =>
            Row(
                $"field-{occasion}-{field.Id}",
                $"{field.Path}：{description}",
                [(field.Area, Load), (field.Area, Save)],
                body
            );

        yield return At(
            "fresh",
            "設定ファイルが無い状態で何も変えずに保存しても、既定値を書き固めない",
            h =>
            {
                h.SaveSettings(Open(h, field.Kind));

                field
                    .Read(h.Store().Load())
                    .Should()
                    .Be(field.Read(new AiSettings()), FieldReasons.Untouched);
            }
        );

        yield return At(
            "open-unreadable",
            "開くときだけ設定ファイルが読めず、何も変えずに保存しても、ファイルの値が残る",
            h =>
            {
                SeedAll(h);
                var vm = OpenWhileUnreadable(h, field.Kind);

                h.SaveSettings(vm);

                field.Read(h.Store().Load()).Should().Be(field.First, FieldReasons.Untouched);
            }
        );

        yield return At(
            "open-unreadable-then-edit",
            "開くときだけ設定ファイルが読めず、この欄だけを変えて保存すると、この欄だけが変わる",
            h =>
            {
                SeedAll(h);
                var vm = OpenWhileUnreadable(h, field.Kind);
                var edited = field.Get(vm) == field.Second ? field.First : field.Second;
                WriteDirectly(h, field.Path, field.Other(edited));
                var before = SnapshotOf(h);

                field.Set(vm, edited);
                h.SaveSettings(vm);

                field.Read(h.Store().Load()).Should().Be(edited, FieldReasons.Changed);
                AssertOnlyChanged(h, before, [field.Path, field.WrittenWith ?? field.Path]);
            }
        );

        if (field.IsShared)
        {
            foreach (var staleKind in Enum.GetValues<AiDialogKind>())
            {
                yield return At(
                    $"other-screen-first-stale-{(staleKind == AiDialogKind.AiChat ? "chat" : "mock")}",
                    "もう片方の画面が変えて保存した後に、古い値の画面を何も変えずに保存しても、新しい値が残る",
                    h =>
                    {
                        SeedAll(h);
                        var stale = Open(h, staleKind);
                        var other = Open(
                            h,
                            staleKind == AiDialogKind.AiChat
                                ? AiDialogKind.MockGeneration
                                : AiDialogKind.AiChat
                        );
                        field.Set(other, field.Second);
                        h.SaveSettings(other);

                        h.SaveSettings(stale);

                        field
                            .Read(h.Store().Load())
                            .Should()
                            .Be(field.Second, FieldReasons.Untouched);
                    }
                );
            }
        }
        else
        {
            yield return At(
                "other-process-first",
                "ほかのプロセスが変えた後に、古い値の画面を何も変えずに保存しても、新しい値が残る",
                h =>
                {
                    SeedAll(h);
                    var vm = Open(h, field.Kind);
                    WriteDirectly(h, field.Path, field.Second);

                    h.SaveSettings(vm);

                    field.Read(h.Store().Load()).Should().Be(field.Second, FieldReasons.Untouched);
                }
            );
        }

        yield return At(
            "changed-back",
            "変えてから元へ戻した欄は、変えていない欄として扱う",
            h =>
            {
                SeedAll(h);
                var vm = Open(h, field.Kind);
                field.Set(vm, field.Second);
                field.Set(vm, field.First);
                WriteDirectly(h, field.Path, field.Second);

                h.SaveSettings(vm);

                field.Read(h.Store().Load()).Should().Be(field.Second, FieldReasons.Untouched);
            }
        );

        yield return At(
            "saved-then-changed-elsewhere",
            "保存した後にほかで変わった値は、何も変えない次の保存で戻さない",
            h =>
            {
                SeedAll(h);
                var vm = Open(h, field.Kind);
                field.Set(vm, field.Second);
                h.SaveSettings(vm);
                field.Read(h.Store().Load()).Should().Be(field.Second, FieldReasons.Changed);
                WriteDirectly(h, field.Path, field.First);

                h.SaveSettings(vm);

                field.Read(h.Store().Load()).Should().Be(field.First, FieldReasons.Untouched);
            }
        );

        yield return At(
            "save-failed-then-retried",
            "保存できなかった変更は、次の保存でファイルに入る",
            h =>
            {
                SeedAll(h);
                var vm = Open(h, field.Kind);
                field.Set(vm, field.Second);

                using (LockSettings(h))
                {
                    var act = () => h.SaveSettings(vm);
                    act.Should().Throw<IOException>();
                }

                h.SaveSettings(vm);

                field.Read(h.Store().Load()).Should().Be(field.Second, FieldReasons.Changed);
            }
        );

        yield return At(
            "reopened",
            "変えて保存した値は、開き直した画面に出る",
            h =>
            {
                SeedAll(h);
                var vm = Open(h, field.Kind);
                field.Set(vm, field.Second);
                h.SaveSettings(vm);

                field.Get(Open(h, field.Kind)).Should().Be(field.Second, FieldReasons.Changed);
            }
        );

        if (!field.IsText)
        {
            yield break;
        }

        foreach (var (name, typed) in new[] { ("empty", ""), ("blank", "   ") })
        {
            yield return At(
                $"typed-{name}",
                "空・空白にして保存すると、開き直しても空のまま",
                h =>
                {
                    SeedAll(h);

                    // ローカル LLM の空の URL は既定の URL で補うので、補わない接続先で見る
                    WriteDirectly(h, "ChatUi.ApiProvider", nameof(AiProvider.Claude));
                    WriteDirectly(h, "MockUi.ApiProvider", nameof(AiProvider.Claude));
                    var vm = Open(h, field.Kind);
                    field.Set(vm, typed);
                    h.SaveSettings(vm);

                    field.Get(Open(h, field.Kind)).Should().BeEmpty(FieldReasons.EmptyIsKept);
                }
            );
        }

        yield return At(
            "typed-padded",
            "前後に空白を付けた値は、空白を除いて保存する",
            h =>
            {
                SeedAll(h);
                var vm = Open(h, field.Kind);
                field.Set(vm, $"  {field.Second}  ");
                h.SaveSettings(vm);

                field.Read(h.Store().Load()).Should().Be(field.Second, FieldReasons.Changed);
            }
        );

        yield return At(
            "only-padding-added",
            "前後に空白を足しただけの欄は、変えていない欄として扱う",
            h =>
            {
                SeedAll(h);
                var vm = Open(h, field.Kind);
                field.Set(vm, $"  {field.First}  ");
                WriteDirectly(h, field.Path, field.Second);

                h.SaveSettings(vm);

                field.Read(h.Store().Load()).Should().Be(field.Second, FieldReasons.Untouched);
            }
        );
    }

    /// <summary>画面を開く（表示のときの復元まで）</summary>
    private static ChatConnectionSettingsViewModel Open(
        ConnectionSettingsHarness h,
        AiDialogKind kind
    )
    {
        var vm = h.Create(kind);
        h.LoadSettings(vm);
        vm.Initialize();
        vm.SelectedBackend = vm.InitialBackend;
        return vm;
    }

    /// <summary>設定ファイルが読めない間に画面を開く（開き終えたら読めるようになる）</summary>
    private static ChatConnectionSettingsViewModel OpenWhileUnreadable(
        ConnectionSettingsHarness h,
        AiDialogKind kind
    )
    {
        using (LockSettings(h))
        {
            return Open(h, kind);
        }
    }

    /// <summary>設定ファイルをほかのプロセスの代わりに排他で開く</summary>
    private static FileStream LockSettings(ConnectionSettingsHarness h) =>
        new(h.SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None);

    /// <summary>すべての欄に既定と違う値を置き、Codex のプロバイダーの候補をそろえる</summary>
    private static void SeedAll(ConnectionSettingsHarness h)
    {
        h.CodexConfig = () =>
            new CodexConfigToml
            {
                ProviderNames = new List<string> { "provider-a", "provider-b" },
            };
        var settings = h.Store().Load();

        foreach (var field in SettingsFields)
        {
            field.Write(settings, field.First);
        }

        h.Store().Save(settings).Should().BeTrue();
    }

    /// <summary>画面を通さずに、ファイルの欄 1 つを書き換える</summary>
    private static void WriteDirectly(ConnectionSettingsHarness h, string path, string value)
    {
        var store = h.Store();
        var settings = store.Load();
        SettingsFields.Single(field => field.Path == path).Write(settings, value);
        store.Save(settings).Should().BeTrue();
    }

    /// <summary><see cref="SeedAll"/> が置く値</summary>
    private static Dictionary<string, string?> SeededValues() =>
        SettingsFields.ToDictionary(field => field.Path, field => (string?)field.First);

    /// <summary>ファイルのすべての欄の値</summary>
    private static Dictionary<string, string?> SnapshotOf(ConnectionSettingsHarness h)
    {
        var settings = h.Store().Load();
        return SettingsFields.ToDictionary(field => field.Path, field => field.Read(settings));
    }

    /// <summary><paramref name="changed"/> のほかの欄が、前の値のまま残っていることを表明する</summary>
    private static void AssertOnlyChanged(
        ConnectionSettingsHarness h,
        Dictionary<string, string?> before,
        IReadOnlyCollection<string> changed
    ) =>
        SnapshotOf(h)
            .Where(entry => !changed.Contains(entry.Key) && entry.Value != before[entry.Key])
            .Select(entry => $"{entry.Key}: {before[entry.Key]} → {entry.Value}")
            .Should()
            .BeEmpty(FieldReasons.Untouched);
}
