using AwesomeAssertions;
using QuickER.AI;
using QuickER.AI.Mock;
using QuickER.AI.UI;
using QuickER.Tests.TestSupport.Engines;
using static QuickER.Tests.AI.Mock.Dialog.MockDialogOp;
using static QuickER.Tests.AI.Mock.Dialog.MockDialogState;

namespace QuickER.Tests.AI.Mock.Dialog;

internal static partial class MockDialogRows
{
    private const string StartModel = "start-model";
    private const string StartKey = "start-key";
    private const string ChangedModel = "changed-model";
    private const string ChangedKey = "changed-key";

    /// <summary>生成の途中か後に変える接続の欄</summary>
    private enum ConnectionChange
    {
        /// <summary>プロバイダーを OpenAI へ（モデルとキーも入れ直す）</summary>
        ProviderToOpenAi,

        /// <summary>プロバイダーを Claude へ（モデルとキーも入れ直す）</summary>
        ProviderToClaude,

        /// <summary>モデル</summary>
        Model,

        /// <summary>キー</summary>
        Key,

        /// <summary>URL</summary>
        Url,

        /// <summary>キーを空にする</summary>
        KeyCleared,
    }

    /// <summary>生成を止める所の全部と、行の Id の部分・説明</summary>
    private static (ConnectionProbePoint Point, string Id, string Description)[] ConnectionPoints =>
        [
            (ConnectionProbePoint.BeforeEngine, "before-engine", "エンジンを作る前"),
            (ConnectionProbePoint.AfterFirstTurn, "after-first-turn", "1 つ目のターンの後"),
        ];

    /// <summary>生成の途中で変える欄の全部（始めのプロバイダー・変える欄・行の Id の部分・説明）</summary>
    /// <remarks>
    /// Claude から始める行は、キーが必須のプロバイダーでキーを空にしたときに、生成が送れなくならないことを見る
    /// （ローカル LLM のキーは任意なので、空でも送れると答える）。
    /// </remarks>
    private static (
        AiProvider Start,
        ConnectionChange Change,
        string Id,
        string Description
    )[] ConnectionChangesDuringGeneration =>
        [
            (
                AiProvider.LocalLlm,
                ConnectionChange.ProviderToOpenAi,
                "provider-openai",
                "プロバイダーを OpenAI へ変えて"
            ),
            (
                AiProvider.LocalLlm,
                ConnectionChange.ProviderToClaude,
                "provider-claude",
                "プロバイダーを Claude へ変えて"
            ),
            (AiProvider.LocalLlm, ConnectionChange.Model, "model", "モデルを変えて"),
            (AiProvider.LocalLlm, ConnectionChange.Key, "key", "キーを変えて"),
            (AiProvider.LocalLlm, ConnectionChange.Url, "url", "URL を変えて"),
            (AiProvider.LocalLlm, ConnectionChange.KeyCleared, "key-cleared", "キーを空にして"),
            (
                AiProvider.Claude,
                ConnectionChange.KeyCleared,
                "claude-key-cleared",
                "Claude のキーを空にして"
            ),
        ];

    /// <summary>始めた生成の送り先と、会話のターン中の接続の設定</summary>
    private static IEnumerable<ScenarioRow<MockDialogCase>> ConnectionRows() =>
        [
            .. ConnectionPoints.SelectMany(point =>
                ConnectionChangesDuringGeneration.Select(change =>
                    Row(
                        $"connection-generation-{point.Id}-{change.Id}",
                        $"生成の途中（{point.Description}）に{change.Description}も、始めたときの設定のまま最後まで送る",
                        [(GenRun, Backend), (GenRun, Generate)],
                        h =>
                            ChangeDuringGenerationAsync(h, point.Point, change.Start, change.Change)
                    )
                )
            ),
            .. new[]
            {
                (ConnectionChange.ProviderToOpenAi, "provider-openai", "プロバイダー（OpenAI）"),
                (ConnectionChange.ProviderToClaude, "provider-claude", "プロバイダー（Claude）"),
                (ConnectionChange.Model, "model", "モデル"),
                (ConnectionChange.Key, "key", "キー"),
                (ConnectionChange.Url, "url", "URL"),
            }.Select(c =>
                Row(
                    $"connection-next-generation-{c.Item2}",
                    $"生成の途中に変えた{c.Item3}は、次の生成が使う（前の生成の写しを持ち続けない）",
                    [(GenRun, Backend), (GenDone, Generate)],
                    h => ChangeThenGenerateAgainAsync(h, c.Item1)
                )
            ),
            Row(
                "connection-factory-refuses-outside-generation",
                "生成の始まる前と終わった後は、生成のエンジンを作れない（画面の設定で黙って作らない）",
                [(GenDone, Generate)],
                async h =>
                {
                    await using var server = await ConnectionProbeServer.StartAsync(StartKey);
                    var (vm, probe, _) = await PrepareConnectionProbeAsync(
                        h,
                        server,
                        AiProvider.LocalLlm
                    );
                    var create = probe.CreateEngineOutsideGeneration;
                    create.Should().Throw<InvalidOperationException>("始まる前は写しが無い");

                    await vm
                        .GenerateMockProjectCommand.ExecuteAsync(null)
                        .WaitAsync(MockDialogHarness.Patience);

                    probe.ThrowIfFailed();
                    create.Should().Throw<InvalidOperationException>("終わったら写しを捨てる");
                }
            ),
            Row(
                "connection-settings-locked-during-turn",
                "会話のターンの実行中だけ API キー接続の設定を編集できず、変わるたびに通知する",
                [(Conversation, Backend), (Turn, Backend)],
                async h =>
                {
                    var vm = h.CreateApiKeyReady();
                    vm.CanEditConnectionSettings.Should().BeTrue("ターンの外では編集できる");
                    var raised = new List<bool>();
                    vm.PropertyChanged += (_, e) =>
                    {
                        if (e.PropertyName == nameof(vm.CanEditConnectionSettings))
                        {
                            raised.Add(vm.CanEditConnectionSettings);
                        }
                    };

                    var engine = await h.StartHeldTurnAsync(vm);

                    vm.CanEditConnectionSettings.Should().BeFalse("ターンの実行中は編集できない");
                    raised
                        .Should()
                        .NotBeEmpty("編集できなくなったことを画面へ通知する")
                        .And.OnlyContain(editable => !editable);
                    raised.Clear();

                    engine.CompleteHeldTurn();

                    vm.CanEditConnectionSettings.Should().BeTrue("ターンが終われば編集できる");
                    raised
                        .Should()
                        .NotBeEmpty("編集できるようになったことを画面へ通知する")
                        .And.OnlyContain(editable => editable);
                }
            ),
        ];

    /// <summary>生成を止めて接続の設定を変え、どのターンも始めたときの設定で送り、最後まで進むことを見る</summary>
    private static async Task ChangeDuringGenerationAsync(
        MockDialogHarness h,
        ConnectionProbePoint point,
        AiProvider startProvider,
        ConnectionChange change
    )
    {
        await using var server = await ConnectionProbeServer.StartAsync(StartKey);
        var (vm, probe, start) = await PrepareConnectionProbeAsync(h, server, startProvider);

        await GenerateWithChangeAsync(
            vm,
            probe,
            point,
            () => Change(vm.Connection, change, server)
        );

        probe.Runs.Should().ContainSingle();
        probe
            .Runs[0]
            .Select(turn => turn.Destination)
            .Should()
            .Equal(
                new[] { start, start },
                "始めた生成は、始めたときのプロバイダー・モデル・キー・URL で最後まで送る"
            );
        probe
            .Runs[0]
            .Should()
            .OnlyContain(turn => turn.Ready, "送れるかの答えも、始めたときの設定で決まる")
            .And.OnlyContain(
                turn =>
                    turn.Attachments == AttachmentSupportResolver.ForApiKeyProvider(start.Provider),
                "添付できる種類の答えも、始めたときの設定で決まる"
            );
        vm.MockGenSucceeded.Should().BeTrue("後から変えた設定で生成が途中で止まらない");
    }

    /// <summary>生成の途中で接続の設定を変え、次の生成が変えた後の設定で送ることを見る</summary>
    private static async Task ChangeThenGenerateAgainAsync(
        MockDialogHarness h,
        ConnectionChange change
    )
    {
        await using var server = await ConnectionProbeServer.StartAsync(StartKey);
        var (vm, probe, start) = await PrepareConnectionProbeAsync(h, server, AiProvider.LocalLlm);
        var expected = start;

        await GenerateWithChangeAsync(
            vm,
            probe,
            ConnectionProbePoint.AfterFirstTurn,
            () => expected = Change(vm.Connection, change, server)
        );
        expected
            .Should()
            .NotBe(start, "変えた後の送り先が始めの送り先と違わないと、見分けられない");
        server.RequiredKey = expected.Key;
        vm.CanGenerateMockProject.Should()
            .BeTrue($"次の生成を始められる（{vm.MockGenDisabledReason}）");

        await vm
            .GenerateMockProjectCommand.ExecuteAsync(null)
            .WaitAsync(MockDialogHarness.Patience);

        probe.ThrowIfFailed();
        probe.Runs.Should().HaveCount(2);
        probe
            .Runs[1]
            .Select(turn => turn.Destination)
            .Should()
            .Equal(new[] { expected, expected }, "次の生成は、始めるときの画面の設定で送る");
        vm.MockGenSucceeded.Should().BeTrue();
    }

    /// <summary>生成を指定した所で止めて変更を当て、進めて終わりまで待つ</summary>
    private static async Task GenerateWithChangeAsync(
        MockGenerationDialogViewModel vm,
        ConnectionProbeGenerator probe,
        ConnectionProbePoint point,
        Action change
    )
    {
        probe.HoldAt(point);
        var run = vm.GenerateMockProjectCommand.ExecuteAsync(null);

        try
        {
            await probe.WaitUntilHeldAsync(run);
            change();
        }
        finally
        {
            probe.Release();
        }

        await run.WaitAsync(MockDialogHarness.Patience);
        probe.ThrowIfFailed();
    }

    /// <summary>画面を 1 つ持つモックフォルダと始めの接続で、本物の API キーのエンジンを観測する生成の準備をする</summary>
    private static async Task<(
        MockGenerationDialogViewModel Vm,
        ConnectionProbeGenerator Probe,
        ConnectionDestination Start
    )> PrepareConnectionProbeAsync(
        MockDialogHarness h,
        ConnectionProbeServer server,
        AiProvider startProvider
    )
    {
        h.SeedMockFolder();
        var vm = h.CreateWithRealApiKeyEngine();
        var probe = ConnectionProbeGenerator.Attach(vm, server);
        var start = Enter(
            vm.Connection,
            startProvider,
            StartModel,
            StartKey,
            $"{server.BaseUrl}/start/v1"
        );
        vm.MockFolder = h.MockFolder;
        await vm.RefreshMockGenAvailabilityAsync();
        vm.OutputFolder = h.PathOf("out");
        vm.ProjectName = "AcmeMock";
        vm.CanGenerateMockProject.Should()
            .BeTrue($"生成を始められる状態から見る（{vm.MockGenDisabledReason}）");
        return (vm, probe, start);
    }

    /// <summary>接続の設定を変え、変えた後の送り先を返す</summary>
    private static ConnectionDestination Change(
        ChatConnectionSettingsViewModel connection,
        ConnectionChange change,
        ConnectionProbeServer server
    )
    {
        switch (change)
        {
            case ConnectionChange.ProviderToOpenAi:
                return Enter(connection, AiProvider.OpenAI, ChangedModel, ChangedKey, null);
            case ConnectionChange.ProviderToClaude:
                return Enter(connection, AiProvider.Claude, ChangedModel, ChangedKey, null);
            case ConnectionChange.Model:
                connection.ApiModel = ChangedModel;
                break;
            case ConnectionChange.Key:
                connection.ApiKey = ChangedKey;
                break;
            case ConnectionChange.Url:
                connection.EndpointOverride = $"{server.BaseUrl}/changed/v1";
                break;
            case ConnectionChange.KeyCleared:
                connection.ApiKey = string.Empty;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(change), change, null);
        }

        return Entered(connection);
    }

    /// <summary>接続の欄を画面と同じ順（プロバイダー → モデル → キー → URL）で入れ、その送り先を返す</summary>
    private static ConnectionDestination Enter(
        ChatConnectionSettingsViewModel connection,
        AiProvider provider,
        string model,
        string key,
        string? localUrl
    )
    {
        connection.ApiProvider = provider;
        connection.ApiModel = model;
        connection.ApiKey = key;

        if (provider == AiProvider.LocalLlm && localUrl is not null)
        {
            connection.EndpointOverride = localUrl;
        }

        return Entered(connection);
    }

    /// <summary>いま画面に入っている欄の送り先</summary>
    private static ConnectionDestination Entered(ChatConnectionSettingsViewModel connection) =>
        new(
            connection.ApiProvider,
            connection.ApiModel,
            connection.ApiKey,
            connection.ApiProvider switch
            {
                AiProvider.Claude => ConnectionDestination.AnthropicUrl,
                AiProvider.OpenAI => ConnectionDestination.OpenAiUrl,
                _ => connection.EndpointOverride,
            }
        );
}
