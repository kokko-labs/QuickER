using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using QuickER.AI;
using QuickER.AI.Mock.Resources;
using QuickER.Mcp;
using QuickER.Platform;

namespace QuickER.AI.Mock;

/// <summary>
/// API キー方式（OpenAI / Claude / ローカル LLM＝<see cref="ChatTurnEngine"/> 系）で UI 層（WPF / Blazor）を書かせる
/// <see cref="IMockProjectAgent"/> の実装
/// </summary>
/// <remarks>
/// <para>
/// エージェント型（Claude Code / Codex）と異なり、探索や自己修正ループはしない。<b>固定パイプライン</b>で
/// 「共通部（App / MainWindow / ナビゲーション骨格 / DI）→ 各画面（1 画面 1 リクエスト）」を決定的に進め、
/// 実装ファイルは <c>emit_file</c> ツール（<see cref="MockProjectEmitTools"/>）で丸ごと提出させる
/// （読み取り・ビルド実行のツールは与えない＝探索させない）。一貫性は「既提出ファイルの相対パス一覧」を
/// 次リクエストへ引き継いで確保する。
/// </para>
/// <para>
/// パイプライン完了後に <see cref="IBuildRunner"/> で中間ビルドし、失敗ならエラー全文を添えて修正版の
/// 再提出を <b>1 回だけ</b>求める。修正ターン後に実行器内で再ビルドし、その成否を <see cref="MockProjectAgentOutcome"/> へ
/// 反映する（Outcome を自己申告として正直にするため。最終判定は共有オーケストレーターの独立ビルド）。
/// </para>
/// <para>
/// 本エージェント自身が <see cref="IErDiagramToolHost"/> として <c>emit_file</c> を処理する（ツールホスト）。
/// エンジンはコンストラクタ注入のファクトリで生成し、モデル・キー・エンドポイントはファクトリの閉包に閉じ込める。
/// </para>
/// </remarks>
public sealed class ApiKeyMockProjectAgent : IMockProjectAgent, IErDiagramToolHost
{
    /// <summary>MCP サーバー名相当（ツール名の名前空間・API キー方式では表示以外に影響しない）</summary>
    private const string ProfileServerName = "erdesigner_mockproject";

    /// <summary>生成された契約要約の最大文字数（トークン浪費を避けるための上限）</summary>
    private const int GeneratedSummaryMaxChars = 8000;

    /// <summary>emit_file の入力スキーマ（形の検査が呼び出しのたびに定義を作り直さないように持つ）</summary>
    private static readonly object EmitFileSchema = MockProjectEmitTools
        .GetDefinitions()
        .Single(definition => definition.Name == MockProjectEmitTools.EmitFileToolName)
        .InputSchema;

    /// <summary>修正ターンへ添えるビルド出力の最大文字数（契約要約と同じ上限）</summary>
    internal const int BuildOutputMaxChars = GeneratedSummaryMaxChars;

    private readonly Func<ErChatProfile, IErDiagramToolHost, IErChatEngine> _engineFactory;
    private readonly IBuildRunner _buildRunner;

    // ── 1 実行分の状態（RunAsync の間だけ有効） ──

    /// <summary>出力フォルダ（相対パスの基点＝ソリューション直下）</summary>
    private string _workingDirectory = string.Empty;

    /// <summary>中間ビルドの対象ソリューション（<c>{出力フォルダ}/{プロジェクト名}.sln</c>）</summary>
    private string _solutionFilePath = string.Empty;

    /// <summary>生成ターゲットのプロファイル（emit_file の許可拡張子の宣言元）</summary>
    private MockProjectTargetProfile? _targetProfile;

    /// <summary>進捗（AI の応答の断片と、emit のパス等の行）の書き手</summary>
    private MockProgressWriter? _progress;

    /// <summary>これまでに提出済みのファイル相対パス（提出順・重複はしない）</summary>
    private readonly List<string> _emittedFiles = new();

    /// <summary>ファイルを 1 つも提出しなかった共通部・画面のターン（実行の最後に失敗として名指しする）</summary>
    private readonly List<string> _turnsWithoutFiles = new();

    /// <summary>現在のターンで emit_file が受理された回数（0 なら emit なしターン）</summary>
    private int _emitCountThisTurn;

    /// <summary>実行中のエンジン（中断で参照する）</summary>
    private IErChatEngine? _engine;

    /// <summary>直近ターンの完了結果（ターン失敗検出用）</summary>
    private ErChatTurnResult _lastTurnResult = new(true, null);

    /// <summary>エンジンファクトリとビルド検証器を注入して生成する</summary>
    /// <param name="engineFactory">プロファイル・ツールホストを受け取り API キーエンジンを生成するファクトリ（VM の apiKeyEngineFactory と同型）</param>
    /// <param name="buildRunner">中間ビルド検証器</param>
    public ApiKeyMockProjectAgent(
        Func<ErChatProfile, IErDiagramToolHost, IErChatEngine> engineFactory,
        IBuildRunner buildRunner
    )
    {
        _engineFactory = engineFactory ?? throw new ArgumentNullException(nameof(engineFactory));
        _buildRunner = buildRunner ?? throw new ArgumentNullException(nameof(buildRunner));
    }

    /// <inheritdoc />
    /// <remarks>API キーの ready 判定は VM 側（IsBackendReady）が担うため、ここでは常に true を返す。</remarks>
    public bool IsAvailable() => true;

    /// <inheritdoc />
    public string BackendName => Strings.Mock_TabApiKey;

    /// <inheritdoc />
    /// <remarks>
    /// 提出できるのは拡張子ホワイトリスト（<see cref="MockProjectEmitTools.ResolveEmitPath"/>）を通った
    /// UI 層のソースだけで、csproj・<c>global.json</c> のようなビルド設定は構造的に書けない。
    /// 最終ビルドが実行し得るものをこの実行器は生み出せないので false。
    /// </remarks>
    public bool FinalBuildEscapesSandbox => false;

    /// <inheritdoc />
    public async Task<MockProjectAgentOutcome> RunAsync(
        MockProjectAgentRequest request,
        Action<string> onProgress,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(onProgress);

        _workingDirectory = request.WorkingDirectory;
        // 中間ビルドの対象は自分のソリューション（出力フォルダに別のソリューションがあっても対象が揺れない）
        _solutionFilePath = MockProjectScaffoldService.GetSolutionFilePath(
            request.WorkingDirectory,
            request.ProjectName
        );
        _progress = new MockProgressWriter(onProgress);
        _emittedFiles.Clear();
        _turnsWithoutFiles.Clear();
        _lastTurnResult = new ErChatTurnResult(true, null);

        // スキャフォールド済みフォルダから素材（README/mock.json/画面 HTML/style.css/契約要約）を読む
        var materials = ReadMaterials(request);

        // 生成ターゲットのプロファイル（プロンプト文面のターゲット差分と emit_file の許可拡張子の正本）
        var targetProfile = request.Profile;
        _targetProfile = targetProfile;

        // 追加指示はシステムのプロンプトの末尾へ 1 回だけ付ける（エンジンが履歴の先頭に置き、毎ターン再送する）
        var systemPrompt = MockProjectPromptBuilder.BuildApiKeySystemPrompt(
            targetProfile,
            request.ProjectName,
            request.AdditionalInstructions
        );
        var profile = new ErChatProfile(
            () => systemPrompt,
            () => systemPrompt,
            MockProjectEmitTools.GetDefinitions(),
            ProfileServerName
        );

        // ツールホストは本エージェント自身（emit_file を処理する）
        var engine = _engineFactory(profile, this);
        _engine = engine;
        engine.AssistantDeltaReceived += OnAssistantDelta;
        engine.TurnCompleted += OnTurnCompleted;

        try
        {
            await engine.InitializeAsync(cancellationToken).ConfigureAwait(false);
            await engine.StartConversationAsync(cancellationToken).ConfigureAwait(false);

            var total = 1 + materials.Screens.Count;

            // リクエスト 1: 共通部（App / MainWindow / ナビゲーション骨格 / DI）
            EmitLine(string.Format(Strings.Mock_ApiRun_CommonPart, 1, total));
            var commonFailure = await SendTurnAsync(
                    1,
                    Strings.Mock_ApiRun_TurnKindCommon,
                    Strings.Mock_ApiRun_TurnKindCommon,
                    MockProjectPromptBuilder.BuildApiKeyCommonPrompt(
                        targetProfile,
                        request.ProjectName,
                        materials.Schema,
                        materials.ScreensOverview,
                        materials.Stylesheet,
                        materials.GeneratedSummary
                    ),
                    cancellationToken
                )
                .ConfigureAwait(false);

            if (commonFailure is not null)
            {
                return commonFailure;
            }

            // リクエスト 2〜N: 各画面（1 画面 1 リクエスト）
            var index = 1;

            foreach (var screen in materials.Screens)
            {
                index++;
                EmitLine(
                    string.Format(
                        Strings.Mock_ApiRun_Screen,
                        index,
                        total,
                        string.IsNullOrWhiteSpace(screen.Name) ? screen.File : screen.Name
                    )
                );

                var screenHtml = ReadScreenHtml(materials.DesignFolder, screen.File);
                var transitions = DescribeTransitionsFrom(materials.Transitions, screen.File);

                var screenFailure = await SendTurnAsync(
                        index,
                        Strings.Mock_ApiRun_TurnKindScreen,
                        string.Format(
                            Strings.Mock_ApiRun_ScreenTurnLabelFormat,
                            string.IsNullOrWhiteSpace(screen.Name) ? screen.File : screen.Name
                        ),
                        MockProjectPromptBuilder.BuildApiKeyScreenPrompt(
                            targetProfile,
                            request.ProjectName,
                            screen,
                            screenHtml,
                            transitions,
                            _emittedFiles.ToArray()
                        ),
                        cancellationToken
                    )
                    .ConfigureAwait(false);

                if (screenFailure is not null)
                {
                    return screenFailure;
                }
            }

            // 中間ビルド（IBuildRunner）。成功→成功、失敗→修正ターン 1 回だけ→再ビルドして成否を反映
            EmitLine(Strings.Mock_ApiRun_Build);
            var build = await _buildRunner
                .BuildAsync(_solutionFilePath, cancellationToken)
                .ConfigureAwait(false);

            if (build.Success)
            {
                EmitLine(Strings.Mock_ApiRun_BuildOk);
                return CompleteOutcome();
            }

            // 修正ターン（固定 1 回）: ビルドエラー全文を添えて修正版の再提出を求める
            EmitLine(Strings.Mock_ApiRun_BuildFailedFixing);
            var fixFailure = await SendTurnAsync(
                    total + 1,
                    Strings.Mock_ApiRun_TurnKindFix,
                    null,
                    MockProjectPromptBuilder.BuildApiKeyFixPrompt(
                        ExcerptBuildOutput(build.Output, BuildOutputMaxChars),
                        _emittedFiles.ToArray()
                    ),
                    cancellationToken
                )
                .ConfigureAwait(false);

            if (fixFailure is not null)
            {
                return fixFailure;
            }

            // 修正ターン後に再ビルドし、その成否を Outcome へ反映する（自己申告を正直にする）
            EmitLine(Strings.Mock_ApiRun_Rebuild);
            var rebuild = await _buildRunner
                .BuildAsync(_solutionFilePath, cancellationToken)
                .ConfigureAwait(false);

            if (rebuild.Success)
            {
                EmitLine(Strings.Mock_ApiRun_BuildOk);
                return CompleteOutcome();
            }

            EmitLine(Strings.Mock_ApiRun_BuildFail);
            return new MockProjectAgentOutcome(false, Strings.Mock_ApiRun_ErrorBuildFailed, false);
        }
        finally
        {
            engine.AssistantDeltaReceived -= OnAssistantDelta;
            engine.TurnCompleted -= OnTurnCompleted;
            _engine = null;
            _targetProfile = null;

            // エンジン（＝1 実行分）は使い捨てにする
            await engine.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// ビルドが通った実行の結果を返す。ファイルを 1 つも提出しなかった共通部・画面のターンがあれば、失敗にして名指しする
    /// </summary>
    /// <remarks>
    /// やり直しはしない。ファイルを出さないのはたいてい材料が足りないため（設計の画面が図に無いエンティティを使う、など）で、
    /// 同じ材料でやり直しても同じになりやすい。残りの画面と中間ビルドは続けて、できた分は調べられるように残す。
    /// </remarks>
    private MockProjectAgentOutcome CompleteOutcome() =>
        _turnsWithoutFiles.Count == 0
            ? new MockProjectAgentOutcome(true, null, false)
            : new MockProjectAgentOutcome(
                false,
                string.Format(
                    Strings.Mock_ApiRun_ErrorTurnsWithoutFilesFormat,
                    string.Join(", ", _turnsWithoutFiles)
                ),
                false
            );

    /// <inheritdoc />
    public Task InterruptAsync() => _engine?.InterruptAsync() ?? Task.CompletedTask;

    /// <summary>
    /// 1 ターンを送信し、キャンセル・ターン失敗を検査する。失敗なら失敗 Outcome を、続行可能なら null を返す。
    /// emit なしターンはログのみで続行する（最終判定は中間ビルドに委ねる）。
    /// エンジンが応答の終わり方を返したら、ターンの番号と種類を添えて 1 行ログに残す（<see cref="EmitTurnDiagnostics"/>）
    /// </summary>
    /// <param name="turnNumber">ターンの番号（共通部が 1・画面が 2 から・修正が最後）</param>
    /// <param name="turnKind">ターンの種類の表示名（共通部・画面・修正）</param>
    /// <param name="requiredFilesLabel">
    /// ファイルを提出すべきターンの名前（共通部・画面 'X'）。ファイルが無ければ実行の最後に失敗として名指しする。
    /// 修正のターンは null（出し直さなくても再ビルドが成否を決める）
    /// </param>
    /// <param name="prompt">送るプロンプト</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    private async Task<MockProjectAgentOutcome?> SendTurnAsync(
        int turnNumber,
        string turnKind,
        string? requiredFilesLabel,
        string prompt,
        CancellationToken cancellationToken
    )
    {
        _emitCountThisTurn = 0;
        _lastTurnResult = new ErChatTurnResult(true, null);

        // キャンセル（タイムアウト・中断）は OperationCanceledException として呼び出し側へ伝播させる。
        // ChatTurnEngine は OCE を内部で握って TurnCompleted(false) に変えるため、送信後にトークンを検査する。
        await _engine!
            .SendAsync(prompt, Array.Empty<ChatAttachment>(), cancellationToken)
            .ConfigureAwait(false);

        EmitTurnDiagnostics(turnNumber, turnKind, _lastTurnResult.Diagnostics);
        cancellationToken.ThrowIfCancellationRequested();

        // ターンがエンジン側のエラー（API 失敗等）で失敗したら、そこで打ち切る
        if (!_lastTurnResult.Success && !string.IsNullOrWhiteSpace(_lastTurnResult.Error))
        {
            return new MockProjectAgentOutcome(
                false,
                string.Format(Strings.Mock_ApiRun_ErrorTurnFailedFormat, _lastTurnResult.Error),
                false
            );
        }

        // このターンで 1 度も emit されなかった場合は、ログに残して次へ進み、実行の最後に失敗にする（CompleteOutcome）
        if (_emitCountThisTurn == 0)
        {
            EmitLine(Strings.Mock_ApiRun_NoEmit);

            if (requiredFilesLabel is not null)
            {
                _turnsWithoutFiles.Add(requiredFilesLabel);
            }
        }

        return null;
    }

    /// <summary>
    /// ターンの中の応答の終わり方を 1 行ログに残す（ターンの番号と種類・応答の回数・終了理由・出力のトークン数と送った上限・捨てたブロックの種類）
    /// </summary>
    /// <remarks>
    /// 出すのは <see cref="ErChatTurnDiagnostics"/> の値だけで、プロンプト・応答の本文と接続情報（API キー）は出さない
    /// （診断の型がそれらを持たない）。エンジンが診断を返さないとき（応答が 1 回も無かった）は何も出さない。
    /// </remarks>
    private void EmitTurnDiagnostics(
        int turnNumber,
        string turnKind,
        ErChatTurnDiagnostics? diagnostics
    )
    {
        if (diagnostics is null)
        {
            return;
        }

        EmitLine(
            string.Format(
                Strings.Mock_ApiRun_TurnDiagnosticsFormat,
                turnNumber.ToString(CultureInfo.InvariantCulture),
                turnKind,
                diagnostics.Responses.ToString(CultureInfo.InvariantCulture),
                diagnostics.LastStopReason ?? Strings.Mock_ApiRun_DiagnosticsUnknown,
                diagnostics.OutputTokens?.ToString(CultureInfo.InvariantCulture)
                    ?? Strings.Mock_ApiRun_DiagnosticsUnknown,
                diagnostics.MaxOutputTokens?.ToString(CultureInfo.InvariantCulture)
                    ?? Strings.Mock_ApiRun_DiagnosticsUnknown,
                diagnostics.OmittedBlockKinds.Count == 0
                    ? Strings.Mock_ApiRun_DiagnosticsNone
                    : string.Join(", ", diagnostics.OmittedBlockKinds)
            )
        );
    }

    /// <summary>アシスタントのストリーミング断片を進捗として転送する</summary>
    private void OnAssistantDelta(object? sender, string delta) => _progress?.Write(delta);

    /// <summary>ターン完了を記録する（ターン失敗検出用）</summary>
    private void OnTurnCompleted(object? sender, ErChatTurnResult result) =>
        _lastTurnResult = result;

    /// <summary>emit_file ツールを処理する（本エージェントがツールホスト）</summary>
    public (string Result, bool Success) Execute(string toolName, string argumentsJson)
    {
        if (
            !string.Equals(
                toolName,
                MockProjectEmitTools.EmitFileToolName,
                StringComparison.Ordinal
            )
        )
        {
            return ($"Unknown tool: {toolName}", false);
        }

        string path;
        string content;

        try
        {
            using var document = JsonDocument.Parse(
                string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson
            );
            var root = document.RootElement;

            // 形の崩れはほかのツールの入口と同じ文で断る（配列の要素を読み飛ばす引数は無いので全体を見る）
            if (ToolArgumentShape.Check(EmitFileSchema, root) is { } problem)
            {
                return RejectEmit(ToolArgumentShape.DescribeEnglish(problem));
            }

            path = ToolArguments.GetString(root, "path") ?? string.Empty;
            content = ToolArguments.GetString(root, "content") ?? string.Empty;
        }
        catch (JsonException ex)
        {
            return RejectEmit($"Could not parse the tool arguments (JSON): {ex.Message}");
        }

        // 出力の上限で切れた提出は content が空のまま届く。ログに残さないと、提出が無かったようにしか見えない
        if (string.IsNullOrWhiteSpace(content))
        {
            return RejectEmit("content is empty. Submit the complete file content.");
        }

        if (_targetProfile is null)
        {
            return ("emit_file is only available while a generation run is in progress.", false);
        }

        var resolved = MockProjectEmitTools.ResolveEmitPath(
            _workingDirectory,
            _targetProfile,
            path
        );

        if (!resolved.Ok)
        {
            // 拒否は失敗結果として返し、AI に別パスでの再提出を促す（探索はさせない）
            EmitLine(string.Format(Strings.Mock_ApiRun_EmitRejectedFormat, resolved.Error));
            return (resolved.Error, false);
        }

        try
        {
            var directory = Path.GetDirectoryName(resolved.FullPath);

            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            AtomicFile.WriteAllText(resolved.FullPath, content, TextEncodings.Utf8NoBomLenient);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ($"Failed to write the file: {ex.Message}", false);
        }

        _emitCountThisTurn++;

        // 相対パスを提出済み一覧へ upsert（同一 path の再提出は重複させない）
        if (!_emittedFiles.Contains(resolved.RelativePath, StringComparer.OrdinalIgnoreCase))
        {
            _emittedFiles.Add(resolved.RelativePath);
        }

        EmitLine(string.Format(Strings.Mock_ApiRun_Emit, resolved.RelativePath));

        return ($"Saved '{resolved.RelativePath}'.", true);
    }

    /// <summary>提出を断り、理由をログにも残す（AI へ返す結果と同じ文言）</summary>
    private (string Result, bool Success) RejectEmit(string reason)
    {
        EmitLine(string.Format(Strings.Mock_ApiRun_EmitRejectedFormat, reason));
        return (reason, false);
    }

    /// <summary>進捗として 1 行（改行付き）を転送する</summary>
    private void EmitLine(string line) => _progress?.WriteLine(line);

    // ── 素材の読み取り ──

    /// <summary>スキャフォールド済みフォルダから読み取った素材一式</summary>
    private sealed record Materials(
        string DesignFolder,
        string Schema,
        string Stylesheet,
        string ScreensOverview,
        string GeneratedSummary,
        IReadOnlyList<MockScreen> Screens,
        IReadOnlyList<MockTransition> Transitions
    );

    /// <summary>スキャフォールド済みフォルダから素材（mock.json・style.css・契約要約）を読む</summary>
    private static Materials ReadMaterials(MockProjectAgentRequest request)
    {
        var projectDir = Path.Combine(request.WorkingDirectory, request.ProjectName);
        var designFolder = Path.Combine(
            projectDir,
            MockProjectScaffoldService.DesignFolderRelativePath.Replace(
                '/',
                Path.DirectorySeparatorChar
            )
        );
        var generatedDir = Path.Combine(projectDir, MockProjectScaffoldService.GeneratedFolderName);

        var manifest = ReadManifest(designFolder);
        var stylesheet = ReadTextOrEmpty(
            Path.Combine(designFolder, MockManifest.StylesheetFileName)
        );

        return new Materials(
            DesignFolder: designFolder,
            Schema: manifest.SourceSchema ?? string.Empty,
            Stylesheet: stylesheet,
            ScreensOverview: DescribeScreensOverview(manifest),
            GeneratedSummary: SummarizeGeneratedContracts(generatedDir),
            Screens: manifest.Screens ?? new List<MockScreen>(),
            Transitions: manifest.Transitions ?? new List<MockTransition>()
        );
    }

    /// <summary>design/mock/mock.json を読む（不在・破損は空マニフェストにフォールバック）</summary>
    private static MockManifest ReadManifest(string designFolder)
    {
        var manifestPath = Path.Combine(designFolder, MockManifest.ManifestFileName);

        if (!File.Exists(manifestPath))
        {
            return new MockManifest();
        }

        try
        {
            var json = File.ReadAllText(manifestPath);
            var manifest = JsonSerializer.Deserialize<MockManifest>(
                json,
                MockManifest.SerializerOptions
            );

            if (manifest is null)
            {
                return new MockManifest();
            }

            manifest.Screens ??= new List<MockScreen>();
            manifest.Transitions ??= new List<MockTransition>();

            return manifest;
        }
        catch (JsonException)
        {
            return new MockManifest();
        }
    }

    /// <summary>画面ファイルの HTML を読む（不在と、画面のファイル名として断る名前は空文字＝読まない）</summary>
    /// <remarks>
    /// 名前はマニフェストから来るので、ストアと同じ判定（<see cref="MockFolderStore.CheckScreenFileName"/>）を通す。
    /// 開いた後に書き換えられた <c>mock.json</c> の絶対パスや <c>..</c> で、設計フォルダの外を読まない。
    /// </remarks>
    internal static string ReadScreenHtml(string designFolder, string file)
    {
        if (MockFolderStore.CheckScreenFileName(file) is not null)
        {
            return string.Empty;
        }

        return ReadTextOrEmpty(Path.Combine(designFolder, file));
    }

    /// <summary>ファイルを読む（不在・失敗は空文字）</summary>
    private static string ReadTextOrEmpty(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : string.Empty;
        }
        catch (IOException)
        {
            return string.Empty;
        }
    }

    /// <summary>mock.json の画面一覧と遷移を、共通部プロンプト用の概要テキストへ整形する</summary>
    private static string DescribeScreensOverview(MockManifest manifest)
    {
        var builder = new StringBuilder();

        var screens = manifest.Screens ?? new List<MockScreen>();

        if (screens.Count == 0)
        {
            builder.AppendLine("(no screens yet)");
        }
        else
        {
            foreach (var screen in screens)
            {
                builder.Append("- ").Append(screen.File);

                if (!string.IsNullOrWhiteSpace(screen.Name))
                {
                    builder.Append(" : ").Append(screen.Name);
                }

                if (!string.IsNullOrWhiteSpace(screen.Description))
                {
                    builder.Append(" — ").Append(screen.Description);
                }

                builder.AppendLine();
            }
        }

        var transitions = manifest.Transitions ?? new List<MockTransition>();

        if (transitions.Count > 0)
        {
            builder.AppendLine("Transitions:");

            foreach (var transition in transitions)
            {
                builder.Append("- ").Append(transition.From).Append(" -> ").Append(transition.To);

                if (!string.IsNullOrWhiteSpace(transition.Trigger))
                {
                    builder.Append(" (").Append(transition.Trigger).Append(')');
                }

                builder.AppendLine();
            }
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>指定画面を起点とする遷移を、画面プロンプト用の箇条書きへ整形する</summary>
    private static string DescribeTransitionsFrom(
        IReadOnlyList<MockTransition> transitions,
        string file
    )
    {
        var relevant = transitions
            .Where(t => string.Equals(t.From, file, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (relevant.Count == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();

        foreach (var transition in relevant)
        {
            builder.Append("- ").Append(transition.To);

            if (!string.IsNullOrWhiteSpace(transition.Trigger))
            {
                builder.Append(" (").Append(transition.Trigger).Append(')');
            }

            builder.AppendLine();
        }

        return builder.ToString().TrimEnd();
    }

    // ── データ層（Generated/）の契約要約 ──

    /// <summary>public 型宣言（interface/class/record/record struct/record class/enum/struct）を拾う正規表現</summary>
    /// <remarks>
    /// 種類は <c>record struct</c> / <c>record class</c> を 1 語として先に拾う（<c>record</c> だけを拾うと、
    /// 続く <c>struct</c> を型名と取り違える）。2 つ目のグループは型名、3 つ目は型引数（あれば）。
    /// </remarks>
    private static readonly Regex PublicTypeRegex = new(
        @"\bpublic\s+(?:sealed\s+|abstract\s+|static\s+|partial\s+|readonly\s+)*(interface|class|record\s+struct|record\s+class|record|enum|struct)\s+([A-Za-z_][A-Za-z0-9_]*)(<[^>\r\n]*>)?",
        RegexOptions.Compiled
    );

    /// <summary>名前空間の宣言（ファイルスコープ <c>namespace X;</c> とブロック <c>namespace X {</c>）を拾う正規表現</summary>
    private static readonly Regex NamespaceDeclarationRegex = new(
        @"^[ \t]*namespace[ \t]+([A-Za-z_][A-Za-z0-9_.]*)[ \t]*[;{\r\n]",
        RegexOptions.Compiled | RegexOptions.Multiline
    );

    /// <summary>
    /// 起動時の登録に使う拡張メソッド（<c>public static … Add…(this IServiceCollection …)</c>）の名前を拾う正規表現
    /// </summary>
    private static readonly Regex ServiceRegistrationRegex = new(
        @"\bpublic\s+static\s+[A-Za-z_][A-Za-z0-9_.<>]*\s+(Add[A-Za-z0-9_]*)\s*\(\s*this\s+IServiceCollection\b",
        RegexOptions.Compiled
    );

    /// <summary>名前空間の宣言を持たないファイルの型を示す表記</summary>
    private const string GlobalNamespaceLabel = "(global namespace)";

    /// <summary>
    /// <c>Generated/</c> 配下のデータ層コードを、トークンを浪費しない範囲で要約する
    /// （名前空間とファイル・起動時の登録メソッド・リポジトリ契約のメンバーシグネチャ・名前空間ごとの公開型名）
    /// </summary>
    /// <remarks>
    /// 詳細な規約は README に書かれている前提で、UI から使う「名前空間・名前・シグネチャ」だけを渡す。
    /// データ層は分割出力で型ごとに別の名前空間（<c>…Generated.Entities</c> / <c>…Generated.Repositories</c> など）に
    /// 分かれ、親の <c>…Generated</c> には型が無い。名前空間を渡さないとモデルは using を推測で書くので、
    /// 名前空間の節を先頭に置く（上限で切られても、名前空間と登録メソッドの所在は必ず残る）。
    /// リポジトリ契約は <c>I{Entity}Repository</c> だけでなく、CRUD（GetAll / GetById / Insert / Update /
    /// Delete / Save）を宣言している共有の基底契約 <c>IRemoteRepositoryCore</c> / <c>IRepositoryCore</c> も含める
    /// （per-entity の契約は基底を継承するだけで、CRUD の署名を自分では持たない）。
    /// 公開型の一覧は、図から決まる名前空間を先に、固定の基盤（<c>Runtime*.g.cs</c>）だけの名前空間を最後に並べる。
    /// </remarks>
    internal static string SummarizeGeneratedContracts(string generatedDir)
    {
        if (!Directory.Exists(generatedDir))
        {
            return "(the data layer could not be found)";
        }

        var files = MockProjectFiles
            .Enumerate(generatedDir, "*.cs")
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (files.Count == 0)
        {
            return "(no data-layer files could be found)";
        }

        // 名前空間 → 所属ファイル・公開型（どちらも初出順）
        var namespaceOrder = new List<string>();
        var filesByNamespace = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var typesByNamespace = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var registrations = new List<(string Method, string Namespace)>();
        var repositoryContracts = new List<string>();
        var coreContractCount = 0;

        // 名前空間を一覧へ登録する（既にあればファイルだけを足す）
        void AddNamespace(string name, string relativePath)
        {
            if (!filesByNamespace.TryGetValue(name, out var namespaceFiles))
            {
                namespaceFiles = new List<string>();
                filesByNamespace[name] = namespaceFiles;
                typesByNamespace[name] = new List<string>();
                namespaceOrder.Add(name);
            }

            if (!namespaceFiles.Contains(relativePath))
            {
                namespaceFiles.Add(relativePath);
            }
        }

        foreach (var file in files)
        {
            string text;

            try
            {
                text = File.ReadAllText(file);
            }
            catch (IOException)
            {
                continue;
            }

            var relativePath = Path.GetRelativePath(generatedDir, file).Replace('\\', '/');
            var declarations = NamespaceDeclarationRegex
                .Matches(text)
                .Select(match => (match.Index, Name: match.Groups[1].Value))
                .ToList();

            // 位置にある宣言が属する名前空間（直前の namespace 宣言。無ければグローバル名前空間）
            string NamespaceAt(int index) =>
                declarations
                    .Where(declaration => declaration.Index < index)
                    .Select(d => d.Name)
                    .LastOrDefault()
                ?? GlobalNamespaceLabel;

            if (declarations.Count == 0)
            {
                AddNamespace(GlobalNamespaceLabel, relativePath);
            }

            foreach (var declaration in declarations)
            {
                AddNamespace(declaration.Name, relativePath);
            }

            foreach (Match match in ServiceRegistrationRegex.Matches(text))
            {
                var registration = (match.Groups[1].Value, NamespaceAt(match.Index));

                if (!registrations.Contains(registration))
                {
                    registrations.Add(registration);
                }
            }

            foreach (Match match in PublicTypeRegex.Matches(text))
            {
                var name = match.Groups[2].Value;
                var typeNamespace = NamespaceAt(match.Index);
                AddNamespace(typeNamespace, relativePath);

                if (!typesByNamespace[typeNamespace].Contains(name))
                {
                    typesByNamespace[typeNamespace].Add(name);
                }

                // リポジトリ契約（I{Entity}Repository と共有の基底 I*RepositoryCore）はメンバーシグネチャも
                // 抽出して DI 利用の助けにする
                if (
                    match.Groups[1].Value == "interface"
                    && name.StartsWith('I')
                    && (
                        name.EndsWith("Repository", StringComparison.Ordinal)
                        || name.EndsWith("RepositoryCore", StringComparison.Ordinal)
                    )
                )
                {
                    var members = ExtractInterfaceMemberSignatures(
                        text,
                        match.Index + match.Length
                    );

                    if (members.Count > 0)
                    {
                        // 共有の基底契約（CRUD）は先頭へ置く＝図が大きく要約が上限で切られても届くようにする
                        repositoryContracts.Insert(
                            name.EndsWith("RepositoryCore", StringComparison.Ordinal)
                                ? coreContractCount++
                                : repositoryContracts.Count,
                            $"{name}{match.Groups[3].Value} (namespace {typeNamespace})\n{string.Join("\n", members.Select(m => "  " + m))}"
                        );
                    }
                }
            }
        }

        // 固定の基盤（Runtime*.g.cs）だけを持つ名前空間は後ろへ回す（安定ソート＝それ以外は初出順のまま）
        var orderedNamespaces = namespaceOrder
            .OrderBy(name =>
                filesByNamespace[name]
                    .All(path =>
                        Path.GetFileName(path).StartsWith("Runtime", StringComparison.Ordinal)
                    )
            )
            .ToList();

        var builder = new StringBuilder();

        // 名前空間の節を先頭に置く（上限で切られても残す）
        builder.AppendLine(
            "Namespaces (each file under Generated/ declares its own namespace, and the parent namespace ending in .Generated declares no types, so add a using for every namespace you use):"
        );

        foreach (var name in orderedNamespaces)
        {
            builder
                .Append("- ")
                .Append(name)
                .Append(": ")
                .AppendLine(string.Join(", ", filesByNamespace[name]));
        }

        if (registrations.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine(
                "Startup registration methods (extension methods on IServiceCollection):"
            );

            foreach (var (method, registrationNamespace) in registrations)
            {
                builder
                    .Append("- ")
                    .Append(method)
                    .Append(" (namespace ")
                    .Append(registrationNamespace)
                    .AppendLine(")");
            }
        }

        // 契約の署名を型名の一覧より先に置く（上限で切られるときに、UI から呼ぶ署名のほうを残す）
        if (repositoryContracts.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine("Repository contracts (consumed through dependency injection):");
            builder.AppendLine(string.Join("\n", repositoryContracts));
        }

        var typedNamespaces = orderedNamespaces
            .Where(name => typesByNamespace[name].Count > 0)
            .ToList();

        if (typedNamespaces.Count > 0)
        {
            builder.AppendLine();

            foreach (var name in typedNamespaces)
            {
                builder
                    .Append("Public types in ")
                    .Append(name)
                    .Append(": ")
                    .AppendLine(string.Join(", ", typesByNamespace[name]));
            }
        }

        var summary = builder.ToString().TrimEnd();

        // 上限を超える場合は切り詰める（トークン浪費防止）
        if (summary.Length > GeneratedSummaryMaxChars)
        {
            summary =
                summary[..GeneratedSummaryMaxChars]
                + "\n... (the summary was truncated at its size limit; see the files under Generated/ for the details)";
        }

        return summary;
    }

    /// <summary>
    /// 修正ターンへ添えるビルド出力を上限の長さに収める（エラーの行を優先し、残りの枠を出力の末尾で埋める）
    /// </summary>
    /// <param name="output">ビルドの結合出力</param>
    /// <param name="maxChars">上限の文字数</param>
    /// <remarks>
    /// <c>dotnet build</c> の出力は復元・各プロジェクトの進捗を含めて長くなり得るため、全文を渡すと 1 回きりの
    /// 修正ターンのコンテキストを使い切る。モデルが直すのに要るのはエラーの行なので、それを先頭に集める。
    /// 同じエラーは MSBuild が末尾の要約で繰り返すため、重複は 1 回にまとめる。上限を超えたら省略したことを一文で示す。
    /// </remarks>
    internal static string ExcerptBuildOutput(string output, int maxChars)
    {
        if (string.IsNullOrEmpty(output) || output.Length <= maxChars)
        {
            return output;
        }

        const string Omitted =
            "(the build output was shortened to fit the size limit: the error lines come first, followed by the end of the output)";
        var budget = Math.Max(0, maxChars - Omitted.Length - 2);
        var builder = new StringBuilder();

        foreach (
            var line in output
                .Split('\n')
                .Select(line => line.TrimEnd('\r'))
                .Where(line => line.Contains(": error ", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.Ordinal)
        )
        {
            if (builder.Length + line.Length + 1 > budget)
            {
                break;
            }

            builder.Append(line).Append('\n');
        }

        var remaining = budget - builder.Length;

        if (remaining > 0)
        {
            builder.Append(output[^Math.Min(remaining, output.Length)..]);
        }

        return Omitted + "\n\n" + builder.ToString().TrimEnd();
    }

    /// <summary>インターフェイス宣言直後の <c>{ }</c> ブロックから、メンバーシグネチャ行を抽出する</summary>
    private static IReadOnlyList<string> ExtractInterfaceMemberSignatures(
        string text,
        int declEndIndex
    )
    {
        var open = text.IndexOf('{', declEndIndex);

        if (open < 0)
        {
            return Array.Empty<string>();
        }

        // 波括弧の対応を数えてブロック終端を探す
        var depth = 0;
        var end = -1;

        for (var i = open; i < text.Length; i++)
        {
            if (text[i] == '{')
            {
                depth++;
            }
            else if (text[i] == '}')
            {
                depth--;

                if (depth == 0)
                {
                    end = i;
                    break;
                }
            }
        }

        if (end < 0)
        {
            return Array.Empty<string>();
        }

        var body = text[(open + 1)..end];
        var members = new List<string>();
        var pending = new StringBuilder();

        // 入れ子の波括弧の深さ（既定実装のメソッド本体の中は拾わない）
        var nesting = 0;

        // 「;」で終わる宣言を拾う。CSharpier の整形で引数ごとに改行されたシグネチャは 1 行へまとめる
        // （XML doc コメント・属性は除外する）
        foreach (var rawLine in body.Split('\n'))
        {
            var line = rawLine.Trim();

            if (nesting > 0)
            {
                nesting += line.Count(ch => ch == '{') - line.Count(ch => ch == '}');
                continue;
            }

            if (
                line.Length == 0
                || line.StartsWith("//", StringComparison.Ordinal)
                || line.StartsWith("/*", StringComparison.Ordinal)
                || line.StartsWith('*')
                || (pending.Length == 0 && line.StartsWith('['))
            )
            {
                continue;
            }

            if (line.Contains('{'))
            {
                // 本体つきのメンバー（既定実装）は署名を捨てて本体ごと飛ばす
                pending.Clear();
                nesting = line.Count(ch => ch == '{') - line.Count(ch => ch == '}');
                continue;
            }

            if (pending.Length > 0 && !pending.ToString().EndsWith('('))
            {
                pending.Append(' ');
            }

            pending.Append(line);

            if (!line.EndsWith(';'))
            {
                continue;
            }

            var signature = pending.ToString().Replace("( ", "(").Replace(" )", ")");
            pending.Clear();

            if (signature.Contains('(') && !signature.Contains("=>", StringComparison.Ordinal))
            {
                members.Add(signature);
            }
        }

        return members;
    }
}
