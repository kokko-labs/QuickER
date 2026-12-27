using System.IO;
using QuickER.AI;
using QuickER.AI.Mock.Resources;
using QuickER.Model;
using QuickER.Provider;

namespace QuickER.AI.Mock;

/// <summary>モックプロジェクト生成（第2ステップ）の実行結果</summary>
/// <param name="Success">全体として成功したか</param>
/// <param name="Message">結果メッセージ（成功理由・失敗理由）</param>
/// <param name="OutputDirectory">出力フォルダ（成功・失敗を問わず成果物とログが残る）</param>
/// <param name="LogPath">実行ログのパス（生成まで到達しなかった場合は null）</param>
/// <param name="Interrupted">利用者自身の中断で終了したか（true のとき VM は完了ダイアログを出さない）</param>
/// <param name="BuildDeclined">
/// 最終ビルド前の確認を利用者が取り消したか（true のとき <paramref name="Success"/> は false だが、
/// 失敗ではなく利用者自身の選択＝VM は完了をエラーとして報告しない）
/// </param>
/// <param name="StartDeclined">
/// 実行器を動かす前の確認を断ったか（true のとき何も生成していない。<paramref name="BuildDeclined"/> と同じく、失敗として報告しない）
/// </param>
public sealed record MockProjectGenerationResult(
    bool Success,
    string Message,
    string OutputDirectory,
    string? LogPath,
    bool Interrupted = false,
    bool BuildDeclined = false,
    bool StartDeclined = false
);

/// <summary>
/// 第2ステップ（モックプロジェクト生成）の生成ターゲット（プラットフォーム）。Blazor Web App（既定）と WPF の 2 種
/// </summary>
/// <param name="Id">内部識別子（安定した機械可読キー）</param>
/// <param name="DisplayName">UI に出す表示名</param>
/// <remarks>
/// <para>
/// ターゲットを追加する場合は、この型のインスタンスを増やして <see cref="IMockProjectGenerator.Targets"/> へ載せる
/// （UI は第2ステップの ComboBox で選ばせる）。ターゲット差分（スキャフォールドの csproj／README・
/// ランナーのプロンプト・UI 成果物の検索パターン）は <see cref="MockProjectTargetProfile"/> が一手に束ねており、
/// <see cref="MockProjectTargetProfile.Resolve"/> でターゲットからプロファイルを解決する
/// （<see cref="IMockProjectGenerator"/> の口は変えない）。
/// </para>
/// <para>
/// バックエンド拡張（Codex / Copilot / API キー等）は、共有オーケストレーター <see cref="MockProjectAgentRunner"/> が
/// 受け取る <see cref="IMockProjectAgent"/> seam を別のエージェント実装へ差し替える形で実現する
/// （生成の骨格＝タイムアウト・成果物検証・独立ビルド・ログ保全は共有する）。
/// </para>
/// </remarks>
public sealed record MockProjectTarget(string Id, string DisplayName)
{
    /// <summary>WPF (.NET) ターゲット</summary>
    public static readonly MockProjectTarget Wpf = new("wpf", "WPF (.NET)");

    /// <summary>Blazor Web App (.NET) ターゲット</summary>
    public static readonly MockProjectTarget Blazor = new("blazor", "Blazor Web App");
}

/// <summary>
/// 「確定 HTML → 決定的スキャフォールド → 選択バックエンド（Claude Code / Codex / Copilot / API キー）による UI 層生成 → 最終ビルド検証」を
/// 一括で担う第2ステップの抽象。ViewModel はこの 1 つの seam に依存し、単体テストでフェイクへ差し替える
/// </summary>
public interface IMockProjectGenerator
{
    /// <summary>この生成器が対応する生成ターゲット一覧（<see cref="MockProjectTarget.Blazor"/> / <see cref="MockProjectTarget.Wpf"/>。先頭が UI の既定選択）</summary>
    IReadOnlyList<MockProjectTarget> Targets { get; }

    /// <summary>指定バックエンド（Claude Code / Codex / Copilot / API キー）の実行器が利用可能か</summary>
    bool IsAgentAvailable(ErChatBackendKind backend);

    /// <summary>dotnet SDK が利用可能か（<c>dotnet --version</c> の成否で判定）</summary>
    Task<bool> IsDotnetAvailableAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// スキャフォールドを書き出し、選択バックエンド（Claude Code / Codex / Copilot / API キー）をヘッドレス実行して
    /// モックプロジェクトを生成する
    /// </summary>
    /// <param name="diagram">生成元の ER 図</param>
    /// <param name="mockFolder">デザイン仕様として同梱するモックフォルダのパス（mock.json＋画面 HTML＋共有 style.css）</param>
    /// <param name="additionalInstructions">実装に対する追加指示（空／null なら付与しない）</param>
    /// <param name="outputDirectory">出力フォルダ</param>
    /// <param name="projectName">プロジェクト名</param>
    /// <param name="target">生成ターゲット（<see cref="Targets"/> のいずれか）</param>
    /// <param name="backend">実行バックエンド（Claude Code / Codex / Copilot / API キー）</param>
    /// <param name="model">モデルエイリアス（空なら既定）</param>
    /// <param name="modelProvider">モデルプロバイダー（Codex 用。空なら既定。Claude Code は無視する）</param>
    /// <param name="onProgress">進捗テキストの逐次転送先</param>
    /// <param name="confirm">
    /// 利用者への確認。実行器を動かす前（前の生成が書いてまだ確認していないものがあるとき。どの実行器でも）と、
    /// 最終ビルドの前（エージェントのサンドボックスの外・ユーザー権限で走るため、エージェントがビルド設定を書ける実行器
    /// 〔Codex / Copilot〕だけ）に呼ぶ。<see langword="null"/> は「確認する手段が無い」で、確認の要るものがあれば
    /// 断ったときと同じに扱う
    /// </param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    Task<MockProjectGenerationResult> GenerateAsync(
        ErDiagram diagram,
        string mockFolder,
        string? additionalInstructions,
        string outputDirectory,
        string projectName,
        MockProjectTarget target,
        ErChatBackendKind backend,
        string model,
        string modelProvider,
        Action<string> onProgress,
        Func<MockProjectConfirmation, bool>? confirm = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>実行中の生成を中断する</summary>
    Task InterruptAsync();
}

/// <summary>
/// <see cref="MockProjectScaffoldService"/>（決定的スキャフォールド）と、バックエンド別に構築する
/// <see cref="MockProjectAgentRunner"/>（実行器のオーケストレーション）を束ねる
/// <see cref="IMockProjectGenerator"/> の既定実装
/// </summary>
public sealed class MockProjectGenerator : IMockProjectGenerator
{
    private readonly MockProjectScaffoldService _scaffold;
    private readonly IBuildRunner _buildRunner;
    private readonly MockGenerationRecordStore _records;

    /// <summary>バックエンド別の実行器ファクトリ（組み立てられない構成では null を返す）</summary>
    private readonly Func<ErChatBackendKind, IMockProjectAgent?> _agentFactory;
    private readonly TimeSpan? _timeout;

    /// <summary>
    /// API キーエンジンのファクトリ（プロファイル・ツールホスト受け取り）。API キー実行器の構築に必要で、
    /// モデル・キー・エンドポイントは呼び出し側（VM）の閉包に閉じ込める（生成時点の Connection 状態で解決）
    /// </summary>
    private readonly Func<ErChatProfile, IErDiagramToolHost, IErChatEngine>? _apiKeyEngineFactory;

    /// <summary>実行中のオーケストレーター（生成ごとにバックエンド別で構築する。中断で参照する）</summary>
    private MockProjectAgentRunner? _activeRunner;

    /// <summary>プロバイダレジストリからスキャフォールド・実行器ファクトリ・ビルド検証器を構築する（本番構成）</summary>
    /// <param name="providers">型解決に使う DB プロバイダレジストリ</param>
    /// <param name="records">生成の記録の置き場所</param>
    /// <param name="apiKeyEngineFactory">
    /// API キー実行器が使うエンジンファクトリ（VM の apiKeyEngineFactory と同型）。省略時は API キーバックエンドが選べない
    /// （Claude Code / Codex のみ）。VM は生成時点の Connection 状態を閉じ込めた閉包を渡す
    /// </param>
    public MockProjectGenerator(
        DatabaseProviderRegistry providers,
        MockGenerationRecordStore records,
        Func<ErChatProfile, IErDiagramToolHost, IErChatEngine>? apiKeyEngineFactory = null
    )
    {
        _scaffold = new MockProjectScaffoldService(providers);
        _buildRunner = new DotnetBuildRunner();
        _records = records;
        _apiKeyEngineFactory = apiKeyEngineFactory;
        // 本番はバックエンド別に実行器を構築する（API キーは _apiKeyEngineFactory と _buildRunner を要するため
        // インスタンスメソッドで解決する）。
        _agentFactory = CreateDefaultAgent;
        _timeout = null;
    }

    /// <summary>スキャフォールド・ビルド検証器・実行器ファクトリを注入して生成する（テスト用）</summary>
    /// <param name="scaffold">決定的スキャフォールド</param>
    /// <param name="buildRunner">最終ビルド検証器</param>
    /// <param name="records">生成の記録の置き場所</param>
    /// <param name="agentFactory">バックエンド別の実行器ファクトリ</param>
    /// <param name="timeout">全体タイムアウト（省略時はランナー既定）</param>
    public MockProjectGenerator(
        MockProjectScaffoldService scaffold,
        IBuildRunner buildRunner,
        MockGenerationRecordStore records,
        Func<ErChatBackendKind, IMockProjectAgent> agentFactory,
        TimeSpan? timeout = null
    )
    {
        _scaffold = scaffold;
        _buildRunner = buildRunner;
        _records = records;
        _agentFactory = agentFactory;
        _apiKeyEngineFactory = null;
        _timeout = timeout;
    }

    /// <summary>
    /// 本番の実行器をバックエンド別に構築する（Claude Code / Codex / Copilot / API キー。既定は Claude Code）。
    /// API キー方式でエンジンファクトリが与えられていないときは組み立てられないので null を返す
    /// </summary>
    private IMockProjectAgent? CreateDefaultAgent(ErChatBackendKind backend) =>
        backend switch
        {
            ErChatBackendKind.Codex => new CodexMockProjectAgent(new CodexAppServerClient()),
            ErChatBackendKind.Copilot => new CopilotMockProjectAgent(new CopilotRuntimeClient()),
            ErChatBackendKind.ApiKey => _apiKeyEngineFactory is null
                ? null
                : new ApiKeyMockProjectAgent(_apiKeyEngineFactory, _buildRunner),
            _ => new ClaudeCodeMockProjectAgent(new ClaudeCodeProcessClient()),
        };

    /// <inheritdoc />
    // 先頭が UI の既定選択（Web モックとの親和性が高い Blazor を既定にする）
    public IReadOnlyList<MockProjectTarget> Targets { get; } =
    [MockProjectTarget.Blazor, MockProjectTarget.Wpf];

    /// <inheritdoc />
    /// <remarks>
    /// 純粋な問い合わせなので投げない。API キー方式でエンジンファクトリが与えられていない構成は
    /// 実行器を組み立てられない＝「利用できない」と答える。
    /// </remarks>
    public bool IsAgentAvailable(ErChatBackendKind backend) =>
        _agentFactory(backend)?.IsAvailable() == true;

    /// <inheritdoc />
    public Task<bool> IsDotnetAvailableAsync(CancellationToken cancellationToken = default) =>
        _buildRunner.IsDotnetAvailableAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<MockProjectGenerationResult> GenerateAsync(
        ErDiagram diagram,
        string mockFolder,
        string? additionalInstructions,
        string outputDirectory,
        string projectName,
        MockProjectTarget target,
        ErChatBackendKind backend,
        string model,
        string modelProvider,
        Action<string> onProgress,
        Func<MockProjectConfirmation, bool>? confirm = null,
        CancellationToken cancellationToken = default
    )
    {
        // 生成ターゲット→プロファイル（csproj／README・プロンプト・成果物検索パターンの正本）を解決する
        var profile = MockProjectTargetProfile.Resolve(target);

        // 実行器を組み立てられない構成（エンジンファクトリの無い API キー方式）は、何も書き出す前に止める
        var agent =
            _agentFactory(backend)
            ?? throw new InvalidOperationException(
                $"The {backend} backend cannot run the mock project generation because no chat engine factory was supplied."
            );

        MockProjectGenerationResult NotStarted(
            string message,
            bool interrupted = false,
            bool declined = false
        ) =>
            new(
                Success: false,
                Message: message,
                OutputDirectory: outputDirectory,
                LogPath: null,
                Interrupted: interrupted,
                StartDeclined: declined
            );

        // 1) 消したり書き直したりしてよい指定かを、何かを消す前に確かめる
        try
        {
            MockProjectScaffoldService.EnsureCanRewrite(outputDirectory, projectName, mockFolder);
        }
        catch (Exception ex)
        {
            return NotStarted(string.Format(Strings.Mock_ScaffoldFailedFormat, ex.Message));
        }

        // 記録は、実行器が書ける出力フォルダの中（と、出力フォルダを含む場所）に置かない
        if (MockProjectFiles.PathsOverlap(_records.Folder, outputDirectory))
        {
            return NotStarted(
                string.Format(Strings.Mock_Start_RecordFolderOverlapsFormat, _records.Folder)
            );
        }

        try
        {
            // 2) 生成が終わるまで、ほかの生成を始めさせない
            using var generationLock = _records.AcquireLock();

            // 3) 前の生成が書いてまだ確認していないものを、実行器にもビルドにも読ませる前に確認する
            Task<MockGenerationStartReview> InspectAsync() =>
                Task.Run(
                    () => InspectOutput(outputDirectory, projectName, cancellationToken),
                    cancellationToken
                );

            var review = await InspectAsync().ConfigureAwait(false);

            if (!ConfirmStart(review.Confirmation, confirm, onProgress))
            {
                return NotStarted(Strings.Mock_Result_StartDeclined, declined: true);
            }

            // 確認の画面を開いている間に増えたものは、見せていないので承認に含めない
            if (
                review.Paths.Count > 0
                && !(await InspectAsync().ConfigureAwait(false)).Paths.IsSubsetOf(review.Paths)
            )
            {
                return NotStarted(Strings.Mock_Start_ChangedDuringConfirm);
            }

            cancellationToken.ThrowIfCancellationRequested();

            return await ScaffoldAndRunAsync(
                    diagram,
                    mockFolder,
                    additionalInstructions,
                    outputDirectory,
                    projectName,
                    profile,
                    agent,
                    model,
                    modelProvider,
                    onProgress,
                    confirm,
                    review.OutsideBaseline,
                    cancellationToken
                )
                .ConfigureAwait(false);
        }
        catch (MockGenerationRecordException ex)
        {
            return NotStarted(ex.Message);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return NotStarted(Strings.Mock_Result_Canceled, interrupted: true);
        }
    }

    /// <summary>前の生成のビルド出力を消し、残ったものと、まだ確認していないものを洗い出す</summary>
    /// <remarks>
    /// ビルド出力は、AI が書いたものがビルドで読まれるため、実行器を動かす前（中間ビルドの前）にも消す。消せなかったものは確認に出す。
    /// </remarks>
    private MockGenerationStartReview InspectOutput(
        string outputDirectory,
        string projectName,
        CancellationToken cancellationToken
    ) =>
        MockGenerationStartReview.Inspect(
            _records,
            outputDirectory,
            projectName,
            MockProjectBuildBoundary.ClearBuildOutputs(outputDirectory, projectName),
            cancellationToken
        );

    /// <summary>実行器を動かしてよいかを利用者に確認する（確認するものが無ければ聞かずに true）</summary>
    private static bool ConfirmStart(
        MockProjectConfirmation confirmation,
        Func<MockProjectConfirmation, bool>? confirm,
        Action<string> onProgress
    )
    {
        if (confirmation.Items.Count == 0)
        {
            return true;
        }

        onProgress(confirmation.FormatLog(Strings.Mock_Run_StartReviewItems));

        return confirm?.Invoke(confirmation) == true;
    }

    /// <summary>スキャフォールドを書き出し、実行器の生成と最終ビルドの検証まで進める</summary>
    private async Task<MockProjectGenerationResult> ScaffoldAndRunAsync(
        ErDiagram diagram,
        string mockFolder,
        string? additionalInstructions,
        string outputDirectory,
        string projectName,
        MockProjectTargetProfile profile,
        IMockProjectAgent agent,
        string model,
        string modelProvider,
        Action<string> onProgress,
        Func<MockProjectConfirmation, bool>? confirm,
        IReadOnlyDictionary<string, string> outsideBaseline,
        CancellationToken cancellationToken
    )
    {
        // 1) 決定的スキャフォールド（データ層コード＋csproj＋README＋design/mock/ 同梱）を書き出す
        try
        {
            _scaffold.Scaffold(diagram, outputDirectory, projectName, mockFolder, profile);
        }
        catch (Exception ex)
        {
            return new MockProjectGenerationResult(
                Success: false,
                Message: string.Format(Strings.Mock_ScaffoldFailedFormat, ex.Message),
                OutputDirectory: outputDirectory,
                LogPath: null
            );
        }

        // 2) 選択バックエンドの実行器で 1 回分のオーケストレーションを行い、最終ビルドを検証する
        var runner = new MockProjectAgentRunner(
            agent,
            _buildRunner,
            _records,
            _timeout,
            profile,
            buildTimeout: null,
            confirm: confirm,
            outsideBaseline: outsideBaseline
        );
        _activeRunner = runner;

        try
        {
            var result = await runner
                .RunAsync(
                    outputDirectory,
                    projectName,
                    additionalInstructions,
                    model,
                    modelProvider,
                    onProgress,
                    cancellationToken
                )
                .ConfigureAwait(false);

            return new MockProjectGenerationResult(
                Success: result.Success,
                Message: result.Message,
                OutputDirectory: outputDirectory,
                LogPath: result.LogPath,
                // ユーザー自身の中断（タイムアウトは含めない）を VM へ伝える
                Interrupted: result.Canceled,
                // 最終ビルドの確認取り消しも利用者自身の選択＝VM の提示先の選択に使う。
                // 実行器の失敗・画面の不足があれば、取り消しが無くても失敗なので、利用者自身の選択としては伝えない
                BuildDeclined: result.BuildDeclined
                    && result.ClientSucceeded
                    && !result.ScreensMissing
            );
        }
        finally
        {
            _activeRunner = null;
        }
    }

    /// <inheritdoc />
    public Task InterruptAsync() => _activeRunner?.InterruptAsync() ?? Task.CompletedTask;
}
