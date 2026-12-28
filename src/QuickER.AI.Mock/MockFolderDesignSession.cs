using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using QuickER.AI;
using QuickER.AI.Mock.Resources;
using QuickER.Mcp;
using QuickER.Model;

namespace QuickER.AI.Mock;

/// <summary>画面 HTML が保存されたときの通知内容</summary>
/// <param name="File">保存された画面ファイル名</param>
/// <param name="RevisionNote">この版の変更点（省略時は空文字）</param>
/// <param name="Warnings">機械検証の警告一覧（英語・問題なしなら空）</param>
public sealed record MockScreenSavedEventArgs(
    string File,
    string RevisionNote,
    IReadOnlyList<string> Warnings
);

/// <summary>共有スタイルシートが保存されたときの通知内容</summary>
/// <param name="RevisionNote">この版の変更点（省略時は空文字）</param>
/// <param name="Warnings">機械検証の警告一覧（英語・問題なしなら空）</param>
public sealed record MockStylesheetSavedEventArgs(
    string RevisionNote,
    IReadOnlyList<string> Warnings
);

/// <summary>
/// <see cref="IErChatEngine"/> をラップし、ER スキーマから「モックフォルダ」（画面ごとの HTML＋共有 style.css）を
/// 生成する会話セッション。画面/CSS の保存・取得・削除ツール（<see cref="MockFolderDesignTools"/>）を
/// 内部のツールホストとして処理し、<see cref="MockFolderStore"/> へ委譲する
/// </summary>
/// <remarks>
/// エンジンには <see cref="MockDesignProfile.FolderMockDesign"/> プロファイル
/// （<see cref="MockFolderDesignPrompts"/>／<see cref="MockFolderDesignTools"/>）が注入されている前提。
/// エンジン生成はアプリ側の責務とし、本クラスは会話制御とツール実行に専念する。
/// フォルダ（<see cref="MockFolderStore"/>）は呼び出し側（VM）が CreateNew / Open 済みのものを渡す。
/// </remarks>
public sealed class MockFolderDesignSession : IErDiagramToolHost, IAsyncDisposable
{
    /// <summary>
    /// 会話のツールの入力スキーマ（ツール名で引く。形の検査が呼び出しのたびに定義を作り直さないように持つ）
    /// </summary>
    private static readonly IReadOnlyDictionary<string, object> InputSchemas = MockFolderDesignTools
        .GetDefinitions()
        .ToDictionary(definition => definition.Name, definition => definition.InputSchema);

    /// <summary>壊れたエンティティ宣言（名前が無い・空・文字列でない）を読み飛ばした旨の警告フォーマット（英語・{0}＝要素の位置）</summary>
    private const string EntityNameEmptyWarningFormat =
        "An entity declaration ({0}) was ignored because its 'name' was empty or not a string.";

    /// <summary>壊れたエンティティ宣言（オブジェクトでない要素）を読み飛ばした旨の警告フォーマット（英語・{0}＝要素の位置）</summary>
    private const string EntityNotObjectWarningFormat =
        "An entity declaration ({0}) was ignored because it is not a JSON object (expected {{\"name\": ..., \"operations\": ...}}).";

    /// <summary>壊れた遷移宣言（オブジェクトでない要素）を読み飛ばした旨の警告フォーマット（英語・{0}＝要素の位置）</summary>
    private const string TransitionNotObjectWarningFormat =
        "A transition declaration ({0}) was ignored because it is not a JSON object (expected {{\"to\": ..., \"trigger\": ...}}).";

    /// <summary>壊れた遷移宣言（遷移先が無い・空・文字列でない）を読み飛ばした旨の警告フォーマット（英語・{0}＝要素の位置）</summary>
    private const string TransitionToEmptyWarningFormat =
        "A transition declaration ({0}) was ignored because its 'to' was empty or not a string.";

    /// <summary>文字列でない trigger を空として扱った旨の警告フォーマット（英語・{0}＝要素の位置）</summary>
    private const string TransitionTriggerIgnoredWarningFormat =
        "The 'trigger' of a transition declaration ({0}) was ignored because it is not a string.";

    /// <summary>transitions を省いたために消えた宣言がある旨の警告フォーマット（英語・{0}＝消えた件数）</summary>
    private const string TransitionsClearedWarningFormat =
        "The transitions argument was omitted, so the screen's {0} declared transition(s) were removed. Send all transitions of the screen on every save.";

    /// <summary>正規化で有効な CRUD 操作が無くなり宣言を破棄した旨の警告フォーマット（英語）</summary>
    private const string EntityOperationsInvalidWarningFormat =
        "Entity declaration '{0}' was dropped because it has no valid CRUD operations (only C/R/U/D are allowed).";

    /// <summary>同じ名前のエンティティ宣言を操作の和で 1 つにまとめた旨の警告フォーマット（英語）</summary>
    private const string EntityDeclaredMoreThanOnceWarningFormat =
        "Entity '{0}' was declared more than once; its operations were merged into one declaration.";

    /// <summary>宣言されたエンティティが現在の ER 図に存在しない旨の警告フォーマット（英語）</summary>
    private const string EntityNotInSchemaWarningFormat =
        "Declared entity '{0}' does not exist in the current ER diagram.";

    /// <summary>
    /// 宣言が 1 件も有効でなかったため既存の宣言を残した旨の警告（英語）。空でない配列が全部不正なときに、
    /// 「空配列＝消去」と取り違えて既存の宣言を消さないため
    /// </summary>
    private const string EntityDeclarationsAllInvalidWarning =
        "None of the entity declarations were valid; the screen's existing declarations were kept. Send an empty array to clear them.";

    /// <summary>ツール引数のルートがオブジェクトでないときの失敗詳細（英語・機械向け）</summary>
    private const string ArgumentsNotObjectDetail = "The arguments must be a JSON object.";

    private readonly IErChatEngine _engine;

    private readonly MockFolderStore _store;

    /// <summary>
    /// 直近の会話開始（新規／再開）時点の ER 図のエンティティ名集合（大文字小文字無視・宣言照合用）。
    /// 会話が未開始（Start 前）なら <c>null</c> で、その場合は図照合を行わない
    /// </summary>
    private HashSet<string>? _schemaEntityNames;

    /// <summary>
    /// 初回ターン（会話の開始）が成功したら保存するスキーマのスナップショット（控えが無ければ <c>null</c>）。
    /// 初回ターンの完了で、成否を問わず取り除く
    /// </summary>
    private string? _pendingSourceSchema;

    /// <summary>UI（サイドバー・プレビュー）が参照するモックフォルダのストア</summary>
    public MockFolderStore Store => _store;

    /// <summary>画面が保存されたときに発火する（プレビュー更新用）</summary>
    public event EventHandler<MockScreenSavedEventArgs>? ScreenSaved;

    /// <summary>画面が削除されたときに発火する（引数は削除された画面ファイル名）</summary>
    public event EventHandler<string>? ScreenRemoved;

    /// <summary>共有スタイルシートが保存されたときに発火する</summary>
    public event EventHandler<MockStylesheetSavedEventArgs>? StylesheetSaved;

    /// <summary>応答テキストの逐次断片(エンジンから転送)</summary>
    public event EventHandler<string>? AssistantDeltaReceived;

    /// <summary>ターンの完了（エンジンから転送）</summary>
    public event EventHandler<ErChatTurnResult>? TurnCompleted;

    /// <summary>ステータス文言の変化（エンジンから転送）</summary>
    public event EventHandler<string>? StatusChanged;

    /// <summary>
    /// エンジンファクトリとモックフォルダストアからセッションを生成する。
    /// エンジンはツールホストをコンストラクタで要求し、本セッション自身がそのツールホストであるため相互依存になる。
    /// これを解くため、ファクトリには本セッションへ遅延解決するツールホストを渡してエンジンを生成させ、
    /// 構築完了後にツールホストの解決先を自分自身へ結び付ける（エンジン⇔ツールホストの循環を断つ）
    /// </summary>
    /// <param name="engineFactory">
    /// ツールホストを受け取り、モックフォルダ方式プロファイル注入済みのエンジンを生成するファクトリ。
    /// 引数のツールホストは本セッション自身（画面/CSS ツールを処理する）へ解決される
    /// </param>
    /// <param name="store">対象のモックフォルダストア（呼び出し側で CreateNew / Open 済み）</param>
    public MockFolderDesignSession(
        Func<IErDiagramToolHost, IErChatEngine> engineFactory,
        MockFolderStore store
    )
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));

        var deferred = new DeferredToolHost();
        _engine = engineFactory(deferred);
        // エンジン生成が済み this が有効になったので、ツールホストの解決先を自分自身に確定する
        deferred.Target = this;
        SubscribeEngine();
    }

    /// <summary>エンジンのイベントをセッションのイベントへ転送する</summary>
    private void SubscribeEngine()
    {
        _engine.AssistantDeltaReceived += (_, delta) => AssistantDeltaReceived?.Invoke(this, delta);
        _engine.TurnCompleted += OnEngineTurnCompleted;
        _engine.StatusChanged += (_, status) => StatusChanged?.Invoke(this, status);
    }

    /// <summary>
    /// エンジンのターン完了を転送する。初回ターンが成功で終わったときだけ、控えたスキーマのスナップショットを保存する
    /// </summary>
    /// <remarks>
    /// エンジンの多くは失敗・中断を例外でなく失敗のターン完了で返すので、送信の戻りで保存すると、
    /// AI へ届かなかったスキーマを「伝えた」ことにしてしまう（次の再開が「変更なし」になる）。
    /// 保存できなかったときは、そのターンを失敗として転送する（呼び出し側は初回をやり直し、次の成功で保存し直す）。
    /// </remarks>
    private void OnEngineTurnCompleted(object? sender, ErChatTurnResult result)
    {
        var pending = Interlocked.Exchange(ref _pendingSourceSchema, null);

        if (result.Success && pending is not null)
        {
            try
            {
                _store.UpdateSourceSchema(pending);
            }
            catch (Exception ex)
            {
                result = new ErChatTurnResult(
                    false,
                    string.Format(Strings.Mock_SourceSchemaSaveFailedFormat, ex.Message)
                );
            }
        }

        TurnCompleted?.Invoke(this, result);
    }

    /// <summary>
    /// エンジン生成時にツールホストとして渡し、セッション構築完了後に本セッションへ解決先を確定する遅延ホスト。
    /// エンジン⇔セッションの相互依存（コンストラクタ順序の鶏卵問題）を断つための薄い転送層
    /// </summary>
    private sealed class DeferredToolHost : IErDiagramToolHost
    {
        /// <summary>解決先のツールホスト（構築完了後に設定される）</summary>
        public IErDiagramToolHost? Target { get; set; }

        public (string Result, bool Success) Execute(string toolName, string argumentsJson) =>
            Target is null
                ? ("Session is not initialized.", false)
                : Target.Execute(toolName, argumentsJson);
    }

    /// <summary>
    /// 新規フローで会話を開始する。ER スキーマ記述＋ユーザー補足指示を初回プロンプトとして送信し、
    /// ストアのスキーマスナップショットが空なら、このターンが成功で終わったときに現在スキーマで保存する
    /// </summary>
    /// <param name="diagram">モックの元になる ER 図</param>
    /// <param name="userInstructions">ユーザーからの補足指示（省略可）</param>
    /// <param name="attachments">同梱する添付（省略可・null なら添付なし）</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    public async Task StartNewAsync(
        ErDiagram diagram,
        string? userInstructions,
        IReadOnlyList<ChatAttachment>? attachments,
        CancellationToken cancellationToken = default
    )
    {
        CaptureSchemaEntities(diagram);

        var schema = MockSchemaSerializer.Serialize(diagram);

        // スキーマスナップショットが空（新規作成直後）なら、ターンの成功で現在スキーマを保存する
        var pending = string.IsNullOrWhiteSpace(_store.Manifest.SourceSchema) ? schema : null;

        var prompt = AppendUserInstructions(
            string.Format(Strings.Mock_FolderInitialPromptTemplate, schema),
            userInstructions
        );

        await SendInitialAsync(prompt, pending, attachments, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// 再開フローで会話を開始する。現在スキーマとマニフェストから状態再開プロンプトを組み立てて送信し、
    /// このターンが成功で終わったときにストアのスキーマスナップショットを現在スキーマへ更新する
    /// （送信の失敗・失敗や中断で終わったターンでは更新しない＝次の再開でも「スキーマ変更あり」を AI へ伝える）
    /// </summary>
    /// <param name="diagram">モックの元になる（現在の）ER 図</param>
    /// <param name="userInstructions">ユーザーからの補足指示（省略可）</param>
    /// <param name="attachments">同梱する添付（省略可・null なら添付なし）</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    public async Task StartResumeAsync(
        ErDiagram diagram,
        string? userInstructions,
        IReadOnlyList<ChatAttachment>? attachments,
        CancellationToken cancellationToken = default
    )
    {
        CaptureSchemaEntities(diagram);

        var schema = MockSchemaSerializer.Serialize(diagram);
        var manifest = _store.Manifest;
        // 元のスキーマの記録が無い（一度もターンが成功していない）なら、比べる物が無いので「変わった」と伝えない
        var changed =
            MockResumePrompt.IsSchemaRecorded(manifest)
            && MockResumePrompt.IsSchemaChanged(schema, manifest);

        var prompt = AppendUserInstructions(
            MockResumePrompt.Build(schema, manifest, changed, _store.HasStylesheet),
            userInstructions
        );

        // 元スキーマは、このターンが成功で終わったときに現在の内容へ更新する（次回の差異判定の基準になる）
        await SendInitialAsync(prompt, schema, attachments, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>エンジンを初期化して会話を開始し、初回プロンプトを送信する（新規・再開で共通）</summary>
    /// <param name="prompt">初回プロンプト</param>
    /// <param name="pendingSourceSchema">このターンが成功で終わったら保存するスキーマ（保存しないなら <c>null</c>）</param>
    /// <param name="attachments">同梱する添付（null なら添付なし）</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    private async Task SendInitialAsync(
        string prompt,
        string? pendingSourceSchema,
        IReadOnlyList<ChatAttachment>? attachments,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await _engine.InitializeAsync(cancellationToken).ConfigureAwait(false);
            await _engine.StartConversationAsync(cancellationToken).ConfigureAwait(false);

            // ターンの完了は送信の戻りより先に届くことがあるので、送信の前に控える
            _pendingSourceSchema = pendingSourceSchema;

            await _engine
                .SendAsync(prompt, attachments ?? Array.Empty<ChatAttachment>(), cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            // 送信が例外で終わったら、このターンの完了は来ないので控えを捨てる
            _pendingSourceSchema = null;
            throw;
        }
    }

    /// <summary>初回プロンプト本文へユーザー補足指示（見出し付き）を連結する</summary>
    private static string AppendUserInstructions(string prompt, string? userInstructions)
    {
        if (string.IsNullOrWhiteSpace(userInstructions))
        {
            return prompt;
        }

        return prompt
            + "\n\n"
            + Strings.Mock_PromptUserInstructionsHeading
            + "\n"
            + userInstructions.Trim();
    }

    /// <summary>修正指示を 1 ターンとして送信する（添付は透過的に渡す）</summary>
    /// <param name="feedback">ユーザーの修正指示</param>
    /// <param name="attachments">同梱する添付（省略可・null なら添付なし）</param>
    /// <param name="cancellationToken">キャンセルトークン</param>
    public Task SendFeedbackAsync(
        string feedback,
        IReadOnlyList<ChatAttachment>? attachments = null,
        CancellationToken cancellationToken = default
    ) =>
        _engine.SendAsync(
            feedback,
            attachments ?? Array.Empty<ChatAttachment>(),
            cancellationToken
        );

    /// <summary>実行中のターンを中断する</summary>
    public Task InterruptAsync(CancellationToken cancellationToken = default) =>
        _engine.InterruptAsync(cancellationToken);

    /// <summary>このセッションが抱えるエンジンを破棄する（CLI バックエンドの常駐子プロセスを止める）</summary>
    /// <remarks>
    /// <see cref="InterruptAsync"/> が止められるのは実行中のターンだけで、ターンを実行していない
    /// 常駐プロセス（codex app-server・copilot ランタイム）はエンジンの破棄でしか止まらない。
    /// </remarks>
    public ValueTask DisposeAsync() => _engine.DisposeAsync();

    /// <summary>ツール実行。1 段目の引数の形を検査してから、<see cref="MockFolderDesignTools"/> のツールを振り分ける</summary>
    /// <remarks>
    /// 必須の欠落と 1 段目の型違いは、どのツールも実行する前に断る（既定値で進めると、書き損じた引数の値が黙って消える）。
    /// 配列の要素の崩れは断らず、<c>save_screen</c> が要素ごとに警告して読み飛ばす（1 つの宣言の書き損じで断ると、
    /// AI が画面の HTML 全体を出し直すことになる）。
    /// </remarks>
    public (string Result, bool Success) Execute(string toolName, string argumentsJson)
    {
        try
        {
            using var document = JsonDocument.Parse(
                string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson
            );
            var root = document.RootElement;

            // 引数はオブジェクトでなければならない（配列・文字列のルートでは TryGetProperty が例外を投げる）
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (
                    string.Format(
                        Strings.Mock_ArgumentsParseFailedResult,
                        ArgumentsNotObjectDetail
                    ),
                    false
                );
            }

            if (
                InputSchemas.TryGetValue(toolName, out var schema)
                && ToolArgumentShape.CheckTopLevel(schema, root) is { } problem
            )
            {
                return (ToolArgumentShape.DescribeEnglish(problem), false);
            }

            return toolName switch
            {
                MockFolderDesignTools.SaveScreenToolName => ExecuteSaveScreen(root),
                MockFolderDesignTools.RemoveScreenToolName => ExecuteRemoveScreen(root),
                MockFolderDesignTools.SaveStylesheetToolName => ExecuteSaveStylesheet(root),
                MockFolderDesignTools.GetScreenToolName => ExecuteGetScreen(root),
                MockFolderDesignTools.GetStylesheetToolName => ExecuteGetStylesheet(),
                _ => (string.Format(Strings.Mock_UnknownToolResult, toolName), false),
            };
        }
        catch (JsonException ex)
        {
            return (string.Format(Strings.Mock_ArgumentsParseFailedResult, ex.Message), false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // フォルダの読み書きの失敗（ロック・権限・ディスク満杯）は失敗結果として返す。
            // ストアは書き込みに成功してから変更を確定するので、ここへ来た変更は保存されておらず、
            // 保存の通知（ScreenSaved 等）も発火していない
            return (string.Format(Strings.Mock_ToolFileAccessFailedResult, ex.Message), false);
        }
    }

    /// <summary>save_screen: 画面 HTML を保存し、警告を連結して受領文言を返す</summary>
    private (string Result, bool Success) ExecuteSaveScreen(JsonElement root)
    {
        var file = ToolArguments.GetString(root, "file") ?? string.Empty;
        var name = ToolArguments.GetString(root, "name") ?? string.Empty;
        // 省略と null は null のまま渡し、既存の説明を維持する（空文字は消去）
        var description = ToolArguments.GetString(root, "description");
        var html = ToolArguments.GetString(root, "html") ?? string.Empty;
        var revisionNote = ToolArguments.GetString(root, "revision_note") ?? string.Empty;

        // 遷移とエンティティの宣言をパースし、宣言由来の警告（壊れた要素・正規化破棄・図に無い名前）を先に集める
        var declarationWarnings = new List<string>();
        var transitions = ParseTransitions(root, file, declarationWarnings);
        var entities = ParseEntities(root, declarationWarnings);

        IReadOnlyList<string> validatorWarnings;

        // 省いた transitions は全部消える（同時に置き換える HTML の写しなので据え置かない）。消える宣言があれば知らせる
        if (
            !root.TryGetProperty("transitions", out var given)
            || given.ValueKind is JsonValueKind.Null
        )
        {
            var cleared = _store.Manifest.Transitions.Count(transition =>
                string.Equals(transition.From, file, StringComparison.OrdinalIgnoreCase)
            );

            if (cleared > 0)
            {
                declarationWarnings.Add(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        TransitionsClearedWarningFormat,
                        cleared
                    )
                );
            }
        }

        try
        {
            validatorWarnings = _store.SaveScreen(
                file,
                name,
                description,
                html,
                transitions,
                revisionNote,
                entities
            );
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            // file 不正・html 空/非 HTML・利用者の同名のファイルがあるなどは失敗結果として返す（例外は外へ漏らさない）
            return (ex.Message, false);
        }

        // 宣言由来の警告と機械検証の警告を 1 つの一覧へまとめる
        var warnings =
            declarationWarnings.Count == 0
                ? validatorWarnings
                : declarationWarnings.Concat(validatorWarnings).ToList();

        ScreenSaved?.Invoke(this, new MockScreenSavedEventArgs(file, revisionNote, warnings));

        var result = AppendWarnings(string.Format(Strings.Mock_ScreenSavedResult, file), warnings);

        return (result, true);
    }

    /// <summary>remove_screen: 画面を削除する（未存在は失敗）</summary>
    private (string Result, bool Success) ExecuteRemoveScreen(JsonElement root)
    {
        var file = ToolArguments.GetString(root, "file") ?? string.Empty;

        try
        {
            _store.RemoveScreen(file);
        }
        catch (ArgumentException ex)
        {
            return (ex.Message, false);
        }
        catch (InvalidOperationException)
        {
            // 未存在: 利用可能な画面一覧を添えて失敗を返す
            return (
                string.Format(Strings.Mock_ScreenNotFoundResult, file, DescribeKnownScreens()),
                false
            );
        }

        ScreenRemoved?.Invoke(this, file);

        return (string.Format(Strings.Mock_ScreenRemovedResult, file), true);
    }

    /// <summary>save_stylesheet: 共有スタイルシートを保存し、警告を連結して受領文言を返す</summary>
    private (string Result, bool Success) ExecuteSaveStylesheet(JsonElement root)
    {
        var css = ToolArguments.GetString(root, "css") ?? string.Empty;
        var revisionNote = ToolArguments.GetString(root, "revision_note") ?? string.Empty;

        IReadOnlyList<string> warnings;

        try
        {
            warnings = _store.SaveStylesheet(css, revisionNote);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            // css 空・利用者の style.css があるときは失敗結果として返す（例外は外へ漏らさない）
            return (ex.Message, false);
        }

        StylesheetSaved?.Invoke(this, new MockStylesheetSavedEventArgs(revisionNote, warnings));

        var result = AppendWarnings(Strings.Mock_StylesheetSavedResult, warnings);

        return (result, true);
    }

    /// <summary>get_screen: 画面 HTML を返す（未存在は利用可能な画面一覧を添えて失敗）</summary>
    private (string Result, bool Success) ExecuteGetScreen(JsonElement root)
    {
        var file = ToolArguments.GetString(root, "file") ?? string.Empty;

        string? html;

        try
        {
            html = _store.GetScreenHtml(file);
        }
        catch (ArgumentException ex)
        {
            return (ex.Message, false);
        }

        if (html is null)
        {
            return (
                string.Format(Strings.Mock_ScreenNotFoundResult, file, DescribeKnownScreens()),
                false
            );
        }

        return (html, true);
    }

    /// <summary>get_stylesheet: 共有 CSS をそのまま返す（無い・空なら、まだ無いことを成功で伝える＝引数の誤りではない）</summary>
    private (string Result, bool Success) ExecuteGetStylesheet()
    {
        var css = _store.GetStylesheet();

        return (
            string.IsNullOrWhiteSpace(css) ? Strings.Mock_StylesheetNotCreatedResult : css,
            true
        );
    }

    /// <summary>マニフェスト宣言の画面一覧を、利用可能画面の説明文字列にまとめる</summary>
    private string DescribeKnownScreens()
    {
        var files = _store
            .Manifest.Screens.Select(s => s.File)
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .ToList();

        // "(none)" は英語で固定する（ツール結果として AI へ返る機械向けの構造トークンであり UI 表示ではない）
        return files.Count == 0 ? "(none)" : string.Join(", ", files);
    }

    /// <summary>会話開始時の ER 図から、宣言照合用のエンティティ名集合（<see cref="SchemaNames"/> の規則）を取り込む</summary>
    private void CaptureSchemaEntities(ErDiagram diagram)
    {
        // 生成の前の食い違いの確認（MockSchemaMismatch）と同じ作り方を使う
        _schemaEntityNames = MockSchemaMismatch.SchemaTableNames(diagram);
    }

    /// <summary>
    /// save_screen 引数の entities 配列を <see cref="MockScreenEntity"/> の一覧へ変換する。
    /// entities 未指定（プロパティ不在）なら <c>null</c>（＝既存宣言を維持）を返す。
    /// 壊れた要素（オブジェクトでない・名前が空）は要素ごとに警告して読み飛ばし、正規化での破棄・図に無い名前も <paramref name="warnings"/> へ積む。
    /// 空でない配列の要素が 1 つも有効でなかった（オブジェクトでない・名前が空・操作が全部無効）ときも
    /// <c>null</c> を返して既存宣言を残し、その旨を警告する（消去は明示の空配列だけ）
    /// </summary>
    /// <param name="root">save_screen 引数の JSON ルート</param>
    /// <param name="warnings">宣言由来の警告の集約先（英語）</param>
    /// <returns>宣言一覧（空配列＝消去）／未指定・全要素不正なら null</returns>
    private IReadOnlyList<MockScreenEntity>? ParseEntities(JsonElement root, List<string> warnings)
    {
        if (
            !root.TryGetProperty("entities", out var entitiesElement)
            || entitiesElement.ValueKind != JsonValueKind.Array
        )
        {
            // 省略（または null。配列でない値は入口が断る）＝未指定として扱い、既存宣言を維持する
            return null;
        }

        var parsed = new List<MockScreenEntity>();

        foreach (var (index, element) in entitiesElement.EnumerateArray().Index())
        {
            var position = string.Create(CultureInfo.InvariantCulture, $"entities[{index}]");

            // オブジェクトでない壊れた要素（文字列・数・null など）は警告して読み飛ばす
            if (element.ValueKind != JsonValueKind.Object)
            {
                warnings.Add(string.Format(EntityNotObjectWarningFormat, position));
                continue;
            }

            var entityName = (ToolArguments.GetString(element, "name") ?? string.Empty).Trim();

            // 名前が無い壊れた要素は警告して読み飛ばす
            if (string.IsNullOrEmpty(entityName))
            {
                warnings.Add(string.Format(EntityNameEmptyWarningFormat, position));
                continue;
            }

            parsed.Add(
                new MockScreenEntity
                {
                    Name = entityName,
                    Operations = ToolArguments.GetString(element, "operations") ?? string.Empty,
                }
            );
        }

        // ストアと同一の正規化を適用し、破棄された宣言・図に無い名前を警告する
        var normalization = MockFolderStore.NormalizeEntities(parsed);

        foreach (var merged in normalization.MergedNames)
        {
            warnings.Add(string.Format(EntityDeclaredMoreThanOnceWarningFormat, merged));
        }

        foreach (var discarded in normalization.DiscardedNames)
        {
            warnings.Add(string.Format(EntityOperationsInvalidWarningFormat, discarded));
        }

        // 図のエンティティ名が取れているときのみ実在チェックを行う（未開始なら照合しない）
        if (_schemaEntityNames is not null)
        {
            foreach (var entity in normalization.Entities)
            {
                if (!_schemaEntityNames.Contains(entity.Name))
                {
                    warnings.Add(string.Format(EntityNotInSchemaWarningFormat, entity.Name));
                }
            }
        }

        // 空でない配列が全部不正なら、消去でなく省略として扱う（明示の空配列だけが消去）
        if (entitiesElement.GetArrayLength() > 0 && normalization.Entities.Count == 0)
        {
            warnings.Add(EntityDeclarationsAllInvalidWarning);
            return null;
        }

        return parsed;
    }

    /// <summary>
    /// save_screen 引数の transitions 配列を <see cref="MockTransition"/>（From＝当該画面）へ変換する。
    /// オブジェクトでない要素・遷移先の無い要素は警告して読み飛ばし、文字列でない trigger は警告して空にする
    /// （<paramref name="warnings"/> へ要素ごとに積む）
    /// </summary>
    /// <param name="root">save_screen 引数の JSON ルート</param>
    /// <param name="file">保存する画面のファイル名（遷移の起点）</param>
    /// <param name="warnings">宣言由来の警告の集約先（英語）</param>
    private static IReadOnlyList<MockTransition> ParseTransitions(
        JsonElement root,
        string file,
        List<string> warnings
    )
    {
        if (
            !root.TryGetProperty("transitions", out var transitionsElement)
            || transitionsElement.ValueKind != JsonValueKind.Array
        )
        {
            return Array.Empty<MockTransition>();
        }

        var transitions = new List<MockTransition>();

        foreach (var (index, element) in transitionsElement.EnumerateArray().Index())
        {
            var position = string.Create(CultureInfo.InvariantCulture, $"transitions[{index}]");

            if (element.ValueKind != JsonValueKind.Object)
            {
                warnings.Add(string.Format(TransitionNotObjectWarningFormat, position));
                continue;
            }

            var to = ToolArguments.GetString(element, "to");

            if (string.IsNullOrWhiteSpace(to))
            {
                warnings.Add(string.Format(TransitionToEmptyWarningFormat, position));
                continue;
            }

            var trigger = ToolArguments.GetString(element, "trigger");

            if (
                trigger is null
                && element.TryGetProperty("trigger", out var given)
                && given.ValueKind != JsonValueKind.Null
            )
            {
                warnings.Add(string.Format(TransitionTriggerIgnoredWarningFormat, position));
            }

            transitions.Add(
                new MockTransition
                {
                    From = file,
                    To = to,
                    Trigger = trigger ?? string.Empty,
                }
            );
        }

        return transitions;
    }

    /// <summary>受領文言へ、警告があれば「Warnings:」見出しで英語警告を改行連結する</summary>
    /// <remarks>
    /// 見出しは<b>英語で固定</b>する。警告本体（<see cref="MockContentValidator"/>）が英語正本であり、
    /// ここはツール結果として AI へ返る機械向けの見出しのため（resx <c>Mock_WarningsHeading</c> は
    /// VM 側の UI 表示用に別途残る）。
    /// </remarks>
    private static string AppendWarnings(string baseText, IReadOnlyList<string> warnings)
    {
        if (warnings.Count == 0)
        {
            return baseText;
        }

        // 改行は LF だけで組む（AppendLine は Windows で CRLF になる。ER 図のツールの応答と同じ決まり）
        var builder = new StringBuilder(baseText);
        builder.Append('\n');
        builder.Append("Warnings:");

        foreach (var warning in warnings)
        {
            builder.Append('\n');
            builder.Append("- ");
            builder.Append(warning);
        }

        return builder.ToString();
    }
}
