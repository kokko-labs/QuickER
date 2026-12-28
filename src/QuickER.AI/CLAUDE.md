# QuickER.AI

AI チャットエンジンの共通基盤（WPF 非依存）。内蔵チャットとモック生成の CLI バックエンド（Claude Code / Codex / Copilot）とツール実行の作法を持つ。
`BatchShimProcessGuard` と `.cmd` シムの起動の規則は `src/QuickER.Platform/CLAUDE.md`「.cmd / .bat シムの起動」を参照する。

## OpenAI は Responses API・ローカル LLM は Chat Completions

- API キー方式のドライバは 3 つ：OpenAI は `OpenAiResponsesTurnDriver`（`/v1/responses`）、ローカル LLM は `ChatCompletionsTurnDriver`（OpenAI 互換の `/v1/chat/completions`）、Claude は `AnthropicChatTurnDriver`。`ProviderRoutingTurnDriver` が送るたびに今のプロバイダーで選び、組み立ては `ApiKeyConnection.CreateDriver`（QuickER.AI.UI）の 1 か所。
  - 分ける理由：候補の OpenAI のモデルは、ツールの呼び出しに Responses API が要る（公式の案内）。互換のサーバーは Responses API を持つとは限らない。
- 要求の決まり
  - `store: false` を明示する。省くと応答が OpenAI に保存される。`previous_response_id` は使わず、毎回すべての履歴を送る。
  - 完了した応答の出力の項目（推論・本文・ツールの呼び出し）を、受け取った順のまま書き換えずに次の要求へ戻す。項目は `ChatHistoryItem.ProviderItems` に不透明な値として持ち、読むのは作ったドライバだけ。落とすか書き換えると、モデルが前の推論を使えなくなる。
  - 項目を戻さず本文と呼び出しから組み立てるのは、ほかのドライバの応答・途中で終わった応答・拒否された応答・ID か名前の無い呼び出しを含む応答・推論だけの応答。暗号化した中身の無い推論は、項目の並びから除く（保存していないので OpenAI の側でも復元できない）。
  - 会話の途中でモデルか API キー（組織）を替えても、項目はそのまま戻す。使えない推論は API が外すと公式のガイドにある（Reasoning models の「Reasoning item removal across requests」。理由は `model_mismatch`・`organization_mismatch`）。QuickER の側で判定を写さない。
  - ツールは `strict: false` を明示する。省くと、省略できる引数を持つスキーマが厳密な形へ書き換えられる。
  - 指示は先頭の developer のメッセージで送る（`instructions` は使わない）。
- 応答の決まり
  - 終わりの合図（completed・incomplete）が来た応答だけを履歴に積み、ツールを実行する。合図なしに終わった・切断された・`error` か `failed` が来たときは、届き終えたツールの呼び出しがあっても実行せず、ターンを失敗にする（`ChatResponseInterruptedException`・`ChatResponseFailedException`。案内の文は `AiErrorMessageLocalizer`）。
  - 利用者の中断のトークンは、3 つのドライバとも要求そのものへ渡す（Claude は `CreateStreaming` の引数）。列挙の側（`WithCancellation`）だけに渡すと、データの来ない間の読み取りが止まらず、途切れた後に失敗の案内が出る。中断した応答は履歴に積まないので、同じ会話で次の発話を送れる。
  - 拒否の文は本文と別の部品で来るので、本文として見せる。読まないと空の回答に見える。
- SDK の Responses の型は評価目的の印（OPENAI001）が付いているので、抑制も型も `OpenAiResponsesTurnDriver.cs` の外へ出さない。
- ガード：`ChatDriverTests`（行 `request-shape`・`output-items-round-trip`・`reasoning-without-content-is-dropped`・`refusal-then-continue`・`output-limit-then-continue`・`stream-ends-without-signal`・`stream-connection-cut`・`interrupt-while-waiting`・`interrupt-then-continue`・`interrupt-after-tool-then-continue`）・`Ai/Drivers`・`ProviderRoutingTurnDriverTests`・接続設定の表の行 `apikey-driver-follows-provider`。mutation 実証済み。
- 残余
  - 本物の OpenAI では確かめていない（偽のサーバーは公式の OpenAPI の定義から作った）。
  - 切断と合図なしの後で中断を先に見る検査は、外しても赤にならない。SDK が先に中断を知らせるので、両者が重なる一瞬を確かに起こせない。

## 書き終えたと確かめられない応答

途中で止まった応答のツールの呼び出しは、引数が途中までのことがある。実行すると不完全な引数で図を変えるので、書き終えたと確かめられなければ、届き終えて見える呼び出しも実行せず、履歴に積まずにターンを失敗にする。

- エンジン（`ChatTurnEngine`）の判定は 1 つ：終わり方が `ChatStopKind.Normal` でなく、ツールの呼び出しがあり、`ChatAssistantTurn.ToolCallsComplete` が偽なら止める。止める種類を並べない（種類を足したときに並べ忘れると、黙って実行する）。文脈の上限・フィルター・知らない理由も止まる。
  - 案内の文は、出力の上限なら `Chat_ResponseCutAtOutputLimit`、ほかは終了理由つきの `Chat_ResponseStoppedInToolCallFormat`。本文だけの応答は、届いた分を見せて成功のまま。
  - `ToolCallsComplete` を真にしてよいのは、返す呼び出しの引数が全部届いたことを、呼び出しごとの書き終わりの合図で確かめたドライバだけ。今は `OpenAiResponsesTurnDriver` だけが、出力の上限のほかで真にする（書き終えた項目だけを返す）。Claude とローカル LLM は、フィルターの前に書き終えた呼び出しと途中の呼び出しを区別しないので、偽のままにする。
- ローカル LLM（`ChatCompletionsTurnDriver`）で応答を書き終えた目印は、終了理由（`finish_reason`）だけ。届かないまま終わったら `ChatResponseInterruptedException`（`fromLocalServer: true`。案内はサーバーのログを確かめる文）にする。
  - `[DONE]` では足りない。エラーの後にも送るサーバーがある。
  - 例外が出ないことでも足りない。接続を閉じて終わりを示すサーバーでは、途中で落ちても SDK は例外を出さずに終わる（SDK 2.15.0 で実測）。
  - 終了理由が届いた後の切断は成功にする。後に来るのは使用量だけで、終了理由をツールの呼び出しより先に送るサーバーは無い（Ollama・llama.cpp・vLLM・LocalAI・mlx-lm・KoboldCpp・text-generation-webui のソースで確認。LM Studio は非公開で未確認）。
- ローカル LLM のストリームの中のエラー（HTTP 200 の `{"error":…}`）は、SDK が例外にせず中身の無い更新として渡すので、`ThrowIfServerError` が読んで `ChatResponseFailedException` にする。終了理由と同じチャンクでもエラーが勝つ。
  - 値が null の `error` は普通のチャンクにも付くので、エラーと読まない。欄の有無だけで決めると、普通の応答が失敗になる。
  - エラーのコードは案内へ渡さない（OpenAI のコードとして読まれ、接続先を取り違えた案内になる）。
  - `error` の欄で包まない古い版の形は、終了理由が無いことで失敗になる。
  - SDK の型に無い欄を読む `Patch` は評価目的の印（SCME0001）が付いているので、抑制は `ThrowIfServerError` の外へ出さない。
- ガード：`ChatDriverTests`（行 `end-no-reason`・`end-filtered-in-call`・`end-filtered-in-only-call`・`end-filtered-after-call`・`end-context-window-in-call`・`end-other-reason-in-call`・`end-refusal-with-call`・`end-output-limit-in-call`・`end-completed-with-null-error`・`stream-ends-without-signal`・`stream-connection-cut`・`stream-connection-cut-after-reason`・`stream-error-then-continue`）・`Ai/Drivers`。mutation 実証済み。
- 残余
  - 本物のローカルのサーバーでは確かめていない（偽のサーバーの形は各サーバーのソースから作った）。
  - 終了理由が無いときに中断を先に見る検査は、上の節の残余と同じ理由でテストが守っていない。
  - 案内に終了理由の代わりに種類の名前を出す予備（`StopReason ?? Kind`）は、今のドライバでは届かない。
  - SDK が知らない終了理由（vLLM の `abort` など）は、SDK の例外のまま「予期しないエラー」になる。

## 答えの返らなかった発話

履歴は毎回の要求で全部送り直す。接続先が受け付けない発話（モデルが読めない画像など）が履歴に残ると、文だけの次の発話まで同じ理由で断られ続ける。

- ターンが失敗で終わったら、エンジン（`ChatTurnEngine.CompleteAsFailed`）が履歴の末尾に並ぶ利用者の発話を全部外し、案内に `Chat_UnansweredMessagesNotKept` の 1 行を足してから、完了を知らせる。
  - 失敗の種類は見ない。断り方（HTTP の番号・応答の途中のエラー）は接続先ごとに違い、発話が断られたのかを見分けられない。
  - 末尾の 1 つだけでなく並びの全部を外す。中断した発話は履歴に残るので、断られる原因が前の発話にあることがある。
  - 外すのは通知より先。通知を受けた側は履歴の添付を調べる（`HistoryHasAttachmentsBeyond`）ので、後に外すと、接続先の切り替えで、もう無い添付が落ちると知らせる。
- 末尾がツールの結果なら何も外さず、案内の 1 行も足さない。図は変わった後なので、外すと AI が自分のした操作を忘れてやり直す。
- 中断では外さない。続きの指示は、中断した発話を受けて書かれる。
- CLI のバックエンド（Claude Code・Codex・Copilot）は履歴を CLI の側が持つので、対象にならない。
- ガード：`ChatDriverTests`（行 `http-400-attachment-then-continue`・`http-500-attachment-then-continue`・`http-400-after-tool-then-continue`・`interrupt-then-http-400-then-continue`・`interrupt-attachment-then-continue`・`cut-before-response-then-continue`）・`ChatEngineContractTests`（行 `failure-send-throws-is-reported`・`cancel-foreign-token-is-failure-with-reason`）・`Ai/Drivers`。ドライバの表は、どの行のどのターンにも「案内の 1 行が付く ⇔ 失敗の案内があり、ツールを 1 つも実行していない」の見張りを掛ける。mutation 実証済み（外さない・末尾の 1 つだけ外す・中断でも外す・ツールの記録まで外す・通知の後に外す・1 行を常に出す・出さない、のどれも赤）。

## ローカル LLM の要求の決まり

- 待つ時間に上限を置かず（`NetworkTimeout` は無制限）、送り直さない（`ClientRetryPolicy` は 0 回）。設定は `ChatCompletionsTurnDriver.CreateClientOptions` の 1 か所。
  - SDK の既定の 100 秒は、応答の見出しを待つ間にも断片の間にも掛かる。ローカルのモデルは、読み込みと長い入力の処理で最初の文字まで数分かかることがある。待つのをやめるのは利用者の中断で、どちらの間でもすぐ効く（SDK 2.15.0 で実測：無制限なら 115 秒黙るサーバーの応答が成功し、1 秒での中断は 1 秒で戻る）。
  - 送り直すと、生成を 1 つずつしか動かせないサーバーで同じ質問の生成が重なる。代わりに、モデルの読み込み中に 503 を返すサーバーでは、利用者が送り直すことになる。
  - OpenAI と Claude は SDK の既定のまま（送り直しは混雑の 429・503 に効く）。
- 続いた利用者の発話は 1 つのメッセージにまとめ、中身の無い応答（`ChatHistoryItem.IsEmptyAssistant`）は載せない（`ToChatMessages`）。利用者と応答が交互に並ばない要求を断るモデルがある。履歴は変えない。
  - まとめるときは発話ごとの並びを保ち、画像をその発話の文のすぐ前に置く。画像を先に集めると、どの画像がどの文のものか分からなくなる。
- 応答の無い失敗の案内は `AiErrorMessageLocalizer` が決める。HTTP の番号が 0 の `ClientResultException` は接続の失敗、送り直しをまとめた `AggregateException`（送り直しの残る OpenAI で来る）は最後の失敗の種類に従う。
- ガード：`ChatCompletionsTurnDriverTests.CreateClientOptions_HasNoNetworkTimeout`・`AiErrorMessageLocalizerTests`・`ChatDriverTests`（行 `http-503-request-count`＝送り直しの回数・`interrupt-then-continue`・`interrupt-two-attachments-then-continue`・`empty-response-then-continue`・`refusal-then-continue`・`cut-before-response-then-continue`）・`Ai/Drivers`。mutation 実証済み（時間・回数を既定へ戻す・まとめない・空の応答を載せる・画像を先に集める・案内の 2 つの腕を外す・まとめた例外の最初を使う、のどれも赤）。
- 残余：待つ時間のガードは設定の値だけを見る（100 秒を超えて待つ行は遅いので流さない）。SDK がこの値を見出しと断片の両方に使うことは上の実測が根拠なので、SDK を上げたら測り直す。

## Copilot のシェル許可

- 判定の正本は `CopilotWorkspacePermissionPolicy.IsShellWithinWorkspace`（純関数）。出力フォルダ配下だけを自動承認する。
- **パスが取れないなら、全要素が許可リスト（`dotnet` のみ）のときだけ承認する。** 後段を「いずれかが許可コマンド」にすると `dotnet build && curl … | sh` が先頭の `dotnet` を理由に丸ごと通る。
- コマンドが 1 つも取れない要求も承認しない（何を実行するのか確かめられない）。
- ヘッドレス実行で確認を出す余地が無いので、承認しなかった要求は拒否として確定する。この判定がそのまま権限の広さになる。拒否は `PermissionDeclined` → 進捗ログへコマンド文つきで残す。
- **URL 参照なし・書き込みリダイレクトなしは、パスが取れた枝と取れない枝の両方の前提**にする。許可リストは課さない（`dotnet build src` のようにパスが取れる要求を止めない）。
  外すとパスが配下でも `curl https://… -o x.ps1` や `dotnet build … > build.log` が通り、後者は書き込み先が参照パスの抽出から漏れ得る。
- ガード：`ShellPermissionTests`（OS との境界のエンジンのシェル許可の表。要求の種類 × コマンド・パス・URL・リダイレクト・迂回の 2 因子の組をすべて網羅する）・`OsBoundary/ShellPermission`。mutation 実証済み。
- 残余：ポリシーが読むのはコマンドの分節（`Commands` の各要素の `Identifier`＝実行ファイル名。SDK は生の文字列も渡すが読まない）と `PossiblePaths` / `PossibleUrls` / `HasWriteFileRedirection` だけで、引数を構造として解釈した情報は無い。
  そのため `dotnet` 自体が外へ出る経路（グローバルツールの導入と実行）は塞げない。
  コマンド文の自前構文解析で部分コマンドまで絞る方式は、引用・連結の解釈で静かに外すため採らない。ここは「SDK が渡す情報で表現できる最も狭い規則」であって封じ込めの保証ではない。
- 利用者向けの権限差は `docs/ai-chat.md`（.ja）の「注意」節の表が正本。モック生成での使い方は `src/QuickER.AI.Mock/CLAUDE.md`「AI モック生成」を参照する。

## Copilot の SDK プロトコル

- SDK（Microsoft.Copilot.SDK 2.x）は SDK プロトコル 4 だけを話し、プロトコル 4 を話すのは GitHub Copilot CLI 1.0.113 以降。SDK 1.x（GitHub.Copilot.SDK）はプロトコル 3 だけで、両方を話す版はない。QuickER は利用者が入れた copilot を使うので、組める CLI の版がそのまま利用者の条件になる（`docs/ai-chat.md`（.ja）の Copilot の節）。
- クライアントの設定は `CopilotRuntimeClient.CreateClientOptions` の 1 か所。
  - `Mode = CodingAgent`：SDK 1.x の既定（未指定＝`CopilotCli`）を振る舞いを変えずに改名したもの。SDK がモードを読むのは「Empty かどうか」だけ。チャットを `Empty` へ移すのは振る舞いの変更なので、別の判断。
  - `Runtime = ForSpawnedStdio(path: …, workingDirectory: …)`：パスを渡すと、SDK は同梱のランタイムでなくそのパスを子プロセスとして起動する（旧来の起動の契約＝`--headless --no-auto-update --stdio`）。既定のアプリの中に読み込む形は同梱のランタイムが要る（`CopilotSkipCliDownload=true` で同梱しない）ので使わない。
  - `GitHub = { UseLoggedInUser = true }`：CLI のログイン状態をそのまま使う（`--no-auto-login` を付けない）。
  - SDK 2.x はモードが Empty でないと、子プロセスへ `COPILOT_RUNTIME_PROCESS_FILE_LOGGING=1` を渡す。copilot は起動 1 回ごとに CLI のホームの `logs` へ `process-<時刻>-<PID>.log`（実測 2〜6 KB・起動の情報とセッションの ID で、プロンプトの文は含まない）を書く。CLI を単独で使ったときと同じ置き場なので、docs には書かない（2026-11-21・CLI 1.0.114 で実測）。
- セッションの設定は、会話でもモック生成でも `Hooks.EnableRepositoryHooks = false` を明示する（SDK と CLI の既定に任せない）。QuickER が動かすセッションは、フォルダに置かれたフックを使わない。
  - ガード：`CopilotRuntimeClientConnectionTests.CreateSession_SendsRepositoryHooksDisabled`（ランタイムが受けた要求を、会話とモック生成の両方で見る）。mutation 実証済み。
- 版の合わない CLI では、SDK の起動が `InvalidOperationException`（「SDK protocol version mismatch: SDK supports versions min-max, but server reports version N. …」）で断られる。型で見分けられないので、`TranslateStartFailure` が文言から min・max・N を読む。
  - N < min なら CLI の更新（`Copilot_CliProtocolTooOld`）を、N > max なら QuickER の更新（`Copilot_CliProtocolTooNew`）を案内する例外に包み、元の例外を InnerException に残す。
  - 版を報告しない形は、どちらを更新すべきか決められないので訳さない。版の数（4）はコードに書かず、文言の範囲から読む。
  - 訳は StartAsync が一時フォルダを消した後に投げる。チャット（`Copilot_ConnectFailed` の差し込み）とモック生成の両方へ、共有の `CopilotRuntimeClient` を通って届く。
- 接続断の判定（`IsConnectionLost`）は、SDK 内部の `Microsoft.Copilot.ConnectionLostException` を名前で引く。SDK 2.x はランタイムのエラー応答を IOException に包まずに `RemoteRpcException` で投げる（接続を捨てない側）。
- ガード：
  - `CopilotRuntimeClientConnectionTests.Start_WhenLaunchFails_LeavesNoWorkingDirectory`（行 `protocol-3-runtime`）：製品の StartAsync で本物の SDK に偽のランタイム（`tests/QuickER.Tests.FakeCodexAppServer` の Copilot の型＝第 1 引数 `--headless` で LSP の枠を話し、connect にプロトコル 3 を名乗る）を起動させる。CLI の更新の案内・内側の SDK の文言・一時フォルダの後始末を見る。一時フォルダは、フォルダを作る処理を包んで控えたこのクライアントの 1 つだけを見る（親の `%TEMP%\QuickER\copilot` は QuickER の全プロセスが共有するので、一覧の前後では比べない）。
  - `CopilotRuntimeClientConnectionTests.SdkFailureShapes_AreClassified`：接続断の形と、訳す形（範囲の下・上）・訳さない形（範囲の中・版の報告なし・ほかの例外）の分類。
  - mutation 実証済み：訳を外す・境目の反転・文言の固定文の 1 文字・接続断の旧い型の名前・パスを渡さない、のどれも赤。
- 残余：`Mode` を `Empty` に変える変異は、偽物が connect までしか話さないのでオフラインでは赤にならない。根拠は SDK のソース（モードを読むのは Empty かどうかだけ）と、実機のモック生成。

## Copilot Fusion の強度

- Copilot Fusion は 1 つのモデルではなく、モデル `fusion`（ランタイムの中では合成のモデル `auto`）に強度（Standard / High / Max）を添えて選ぶ。強度を添えない `auto` と、`fusion` に強度 Standard を添えたものは、同じ既定の段（`balance`）で動く（2026-11-30・CLI 1.0.114・SDK 2.0.4 で実測）。
- 接続後のモデルの一覧（`ListModelsAsync`）は `fusion` も強度の名前も返さず、`auto` だけを返す。`CopilotChatEngine` は一覧を `CopilotModelSelection.WithFusionTiers` に通し、`auto` があるときだけ、その位置を `fusion:standard`・`fusion:high`・`fusion:max` に置き換える（3 つの強度を同じ書き方で並べるため。`auto` を手で入力すれば今までどおり渡る）。チャットとモック生成は同じエンジンの一覧を使う。
- 強度はモデルの文字列に含める（`fusion:high`）。設定・モデルの履歴・モック生成の要求は文字列 1 つのまま流れ、`CopilotRuntimeClient.ApplyModel` が `CopilotModelSelection.Split` でモデル `fusion` と強度に分けて、強度を `CapiSessionOptions.FusionTier`（CLI の `--fusion-tier` と同じ）へ書く。強度の無いモデルでは CAPI の設定に触れない。
- `FusionTier` は SDK が試験的 API（MCPSDK001）の印を付けているので、`ApplyModel` の中だけで局所的に抑える（許可の判定の `PermissionDecision` と同じ作法）。
- ガード：`CopilotRuntimeClientSessionTests.ApplyModel_SplitsModelAndFusionTier`（切り分けの表）・`CopilotChatEngineTests.Initialize_LoggedIn_BecomesReadyWithModels`（一覧の表）。mutation 実証済み（接頭辞の判定・大文字小文字・空の強度・小文字化・強度の空白・モデルの置き換え・CAPI の設定の有無・`auto` の有無と大文字小文字・置き換える位置・`auto` を残す・重複の大文字小文字・エンジンからの呼び出し、のどれも赤）。

## CLI バックエンドの作業フォルダ

- 内蔵チャットの CLI バックエンドは作業フォルダを `%TEMP%\QuickER\{backend}\<guid>` へ隔離する。Codex だけアプリの実行フォルダのまま `ApprovalPolicy = never` で走っていると、承認なしにその配下を読めてしまうため。
- `CodexChatEngine.BuildThreadStartOptions` は一時フォルダを遅延生成して `Cwd` に据え、`Sandbox = "read-only"` を**明示**する（既定任せにしない）。
  チャットの仕事は `dynamicTools` 経由の図の編集だけでファイルを書く必要が無いのが、read-only にできる根拠。
- **モック生成側（`CodexMockProjectAgent`）は出力フォルダへ書くのが目的なので `workspace-write` のまま**。これが両者の唯一の差。
- 一時フォルダの作成と削除は 3 バックエンド共有の `BackendWorkingDirectory`（`Create` / `TryDelete`）。破棄時の `TryDelete` は子プロセス停止の後に呼ぶ（掴まれたままだと消せない）。ガード：`BackendWorkingDirectoryTests`。
- codex app-server のプロセス自身も `%TEMP%\QuickER\codex`（`BackendWorkingDirectory.ProcessRoot`）で起動する。
  実測した codex-cli 0.157.1 では設定・AGENTS.md はスレッドの cwd から読まれ、プロセスの作業フォルダは使われない。版の変更で読むようになっても実行フォルダに触れないための二重化。ガード：`CodexAppServerClientStartInfoTests`。
- 会話でない起動（Claude Code のログインの確認・`dotnet --version` の確認）の作業フォルダは `Environment.SystemDirectory` にする。利用者の権限で書き換えられないフォルダなので、そこに置かれた設定を読むことがない。
  - ガード：`ClaudeCodeProcessClientProbeTests`（起動された作業フォルダを見る）・`MockBuildBoundaryTests`（行 `args-sdk-check-runs-in-system-folder`）。mutation 実証済み。
- 会話の Claude Code には `--mcp-config` と一緒に `--strict-mcp-config` を渡し、会話の設定ファイルの MCP サーバーだけを使う。モック生成には設定ファイルを渡さないので付けない。
  - ガード：`ClaudeCodeProcessClientTurnTests.RunTurn_PassesDeclaredArguments`。mutation 実証済み。
- Claude Code のターンとログインの確認は、終了を見届けなかったら（取り消し以外の例外でも）finally で子プロセスを止める。
  - ターン：`ClaudeCodeProcessClientTurnTests` の「取り消し以外の例外でターンを抜けても、claude の子プロセスを止める」
  - ログインの確認：`ClaudeCodeProcessClientProbeTests`（上限時間・破棄・起動直後の破棄で偽の claude〔`.cmd`〕をプロセスツリーごと止めて Unavailable を返す。既定の上限時間は 60 秒＝`DefaultProbeTimeout_IsSixtySeconds`。すぐ終わる claude では `ProbeLogin_WhenClaudeExitsImmediately_ReturnsUnavailableAndReleasesProcess` が控え `_probeProcess` の解放まで見る）

## Codex の送信の取り消しと書き込みロック

- `CodexAppServerClient.SendMessageAsync` は、標準入力への書き込みのタスクを取り消しと競わせて待つ（`WaitAsync`）。書き込みへ渡したトークンだけに頼らない。
  - 子プロセスの標準入力は同期のパイプで、書き込みへ渡したトークンは同期の書き込みの最中にしか効かない。スレッドプールが詰まって書き込みの始まりと取り消しがずれると、取り消しが効かないまま書き込みが止まり続ける（実測：1 秒で取り消した書き込みが 90 秒たっても戻らない）。30 秒の応答のタイムアウトも同じトークンなので、競わせないと要求は取り消しでもタイムアウトでも戻らず、Codex が終わるまで止まる。
  - 取り消しが勝ったら、書き込みの途中かもしれないので接続を捨てる（`AbortConnection`＝子プロセスを止め、パイプが切れて止まっていた書き込みも失敗で終わる）。停止のトークンが勝ったときは接続断の `InvalidOperationException`。
- 書き込みロックは書き込みが終わるまで持ち、ちょうど 1 回手放す。取り消しが先に戻るときは、解放を書き込みの継続へ渡す（finally の 2 つの枝は排他）。先に手放すと、終わっていない書き込みの後ろに次の行が書かれる。手放し忘れると、以後の送信と停止の上限つきの待ち（`WriteDrainLimit`）が止まる。継続の解放は最終破棄の後なら何もしない。
- 書き込みを取り消した要求（`SendRequestAsync`）は、応答待ちを見ずに取り消しの理由（タイムアウトか呼び出し元の取り消し。取り消しの登録と同じ優先順）を返す。接続を捨てた後始末が応答待ちを「接続断」で先に完了させ得るため。応答待ちの例外は観測してから捨てる。
- 取り消しが書き込みの終わりより先に勝つ経路はプールが詰まったときにしか起きないので、テストはテスト専用の `WriteCompletionForTests`（null なら製品の振る舞いは変わらない）で書き込みの終わりを門で止めて通す。
- 取り消しと破棄の経路を確かめるテスト（`CodexAppServerClientConnectionTests` の取り消しの 3 本と破棄の 2 本）は、テスト専用の `RequestTimeoutForTests`（既定は 30 秒＝製品の振る舞い）を `Timeout.InfiniteTimeSpan` にして、30 秒のタイムアウトを外す。起動・破棄・後始末を含むこのテストの待ちはどれも `NamedWait`（上限 3 分）を通し、過ぎたら何を待っていたかを書いて失敗にする（上限の無い待ちが残ると、CI のジョブの上限で打ち切られ、どの待ちか分からない）。
  - 呼び出し元の取り消しとこのタイムアウトは、どちらもスレッドプールで走るタイマーで知らされる。混んだ機械でプールの待ちが 30 秒に届くと、取り消しを処理する時点で両方が立っていて、上の優先順でタイムアウトとして返る（プールを 33 秒塞ぐと、門で止めた書き込みの取り消しもロック待ちの取り消しも `TimeoutException` になる）。テストが自分で取り消しても、そのテストの続きもプールで走るので同じ競争になる。
  - 破棄の 2 本は「破棄の後の決まった秒数の中で終わる」でなく、「上限の中で接続断の失敗で終わる」を表明する（タイムアウトが無いので、終わるなら破棄が終わらせた）。読み口が残る形はパイプが切れないので、停止の取り消しの `InvalidOperationException`（接続断）だけになる。
- ガード：`CodexAppServerClientConnectionTests.Request_CanceledBeforeWriteEnds_ReleasesWriteLockOnceWhenWriteEnds`（取り消しですぐ戻る・書き込みが終わるまでロックの CurrentCount が 0・終わったら 1）・`CodexAppServerClientConnectionTests.Request_WhenWriteIsStuck_CancelsAndAbortsConnection`（取り消しで戻り、接続を捨て、ロックを手放す）。mutation 実証済み（競争を外す・継続の解放を消す・その場でも解放する、のどれも赤）。

## Codex の通知とターンの Id

- `CodexChatEngine` は、終わったと分かっているターンの Id を控え（`_endedTurnIds`）、届いた通知の Id が控えにあるか、分かっている今の Id と違えば捨てる（`IsFromAnotherTurn`）。見るのは完了（`turn/completed`）・差分・エラーの 3 つ。
  - 失敗で終えたターンの完了や差分は、次の送信の後に届くことがある。通すと、次のターンが始まったばかりで終わり、前の回答の続きが次の回答に混ざる。
  - Id を運ばない通知は見分けられないので、今のターンのものとして扱う。
  - 開始の応答の前は今の Id が分からない。自分のターンの通知が応答より先に届き得るので、控えにある Id だけを捨てる。
- Id を控えるのは、ターンを終えたとき（通知の Id と今の Id）と、開始の応答が、そのターンの終わりか次の送信より後に戻ったとき。応答がいまの送信のものでなければ、今の Id を書き換えない（中断が前のターンへ飛ぶ）。遅れた応答の失敗と取り消しも、今のターンを終わらせない（`IsLatestSend`）。
- `willRetry` が真のエラーの通知は、App Server が自分でやり直してターンを続ける知らせなので、状態の文にだけ出す。失敗で終えると、続きの応答が宙に浮き、中断も届かなくなる。
- ガード：`CodexTurnIdentityTests`（今の Id × 届いた Id × 通知の種類 × 前のターンの終わり方の全部の組と、遅れた開始の応答の終わり方 3 つ）・`ChatEngineContractTests`（行 `late-previous-turn-end-does-not-end-next-turn`・`late-previous-turn-delta-stays-out-of-next-answer`・`late-retry-notice-keeps-turn-running`・`late-interrupt-after-retry-notice-reaches-backend`）・`Ai/ChatEngines`。mutation 実証済み。
- 残余
  - 開始の応答の前に取り消したターンの Id は控えられない。その遅れた完了が次の開始の応答より先に届くと、次のターンが終わる。
  - ツールの呼び出しのターンの Id は見ていない。
  - 本物の Codex では確かめていない（`willRetry` と `turnId` の形と意味は Codex の公開ソースで確かめた）。
  - Copilot は同じ形の 2 行（前のターンの終わり・差分）が既知の失敗（`ChatEngineKnownFailures`）。通知がターンの Id を持たないので、同じ直し方は使えない。

## ツール実行と活動通知

- チャットエンジン 4 種（API キー接続・Claude Code・Codex・Copilot）のツール実行と活動通知は `ChatToolInvocation` を通す。次の 2 つは 4 エンジンで同じでなければならない。
  - ディスパッチャ経由で実行し、例外は英語の失敗結果へ畳む
  - 活動通知は購読側の例外から守る
- 通知を保護しないと、購読側（画面）の例外が外側の catch へ落ち、実行済みの呼び出しへ「実行されなかった」合成結果が積まれる。AI がそれを見て同じ操作をやり直す（テーブルの二重追加）。
- 順序は「実行 → 履歴 → 実行済み記録 → 保護つき通知」。通知の失敗は共有キー `Chat_ToolActivityNotifyFailed` で知らせる。
- **引数は `Func<string>` で受け、取り出しも try の内側で行う**。値で受けると呼び出し側の引数評価が try の外で走り、Codex の `arguments` を持たない要求で `JsonElement.GetRawText()` が投げて、応答を送れないまま AI がツール結果を待ち続ける。
- `rethrowCancellation` が 4 エンジンの唯一の差。API キー接続だけが中断を通す（未実行の呼び出しへ合成結果を補って履歴の tool_use↔tool 対応を保つ経路へ渡すため）。
- 承認拒否・許可拒否の通知（`CodexChatEngine.RespondToApprovalAsync` / `CopilotChatEngine.OnPermissionDeclined`）も同じ作法で通す。前者は承認応答の送信より前に呼ぶので、保護しないと購読側の例外で応答まで巻き込まれる。
- ガード：`ChatToolInvocationTests`（作法のテスト）と、4 エンジンのソースの規則（`SourceRuleTests` の規則 `chat-engine-tool-invocation-uses`＝ヘルパーを通ること・`chat-engine-tool-invocation-copies`＝生の失敗文言と裸の `ToolActivityReceived?.Invoke(` が残っていないこと）と、振る舞いを 4 エンジンへ同じ行で流す `ChatEngineContractTests`（行 `tool-host-throws-is-english-failure-result`・`tool-activity-subscriber-throws-still-returns-result`）・`rule:chat-engine-tool-invocation-uses`・`rule:chat-engine-tool-invocation-copies`・`Ai/ChatEngines`。mutation 実証済み。

## チャットエンジンの共通の契約

- ターン・ツール・取り消し・失敗・添付・破棄・接続の準備・会話の契約は、4 エンジン（API キー・Codex・Claude Code・Copilot）へ同じ行で流す網が守る（`tests/QuickER.Tests/AI/ChatEngines/`）。エンジンごとの違いは、アダプタの性質の宣言（出典つき）と期待の文の組み方に置き、行の中でエンジンを名指ししない。
- 宣言で「持たない」とした性質を前提にする行はそのエンジンでは流さず、網羅しない組の一覧（手で書いた静的な一覧）に載せる。宣言を変えて流れる組が増減すると、一覧との照合で赤になる。
- ガード：`ChatEngineContractTests`（行 × エンジン・`Coverage_MatchesGaps`・`Declarations_CoverEveryCapabilityWithEvidence`・`AttachmentSupport_MatchesEngineAndResolver`）・`ChatDriverTests`（API キー接続のドライバ 3 つへ同じ会話と応答を流す）・`Ai/Drivers`。mutation 実証済み。
- ツールの呼び出しの ID の往復はドライバの層の事実なので、契約の行（API キーのアダプタは中立の台本ドライバを使う）ではなくドライバの表が見る。
  - 行 `tool-call-id-round-trips`：本物の `ChatTurnEngine` に本物のドライバを載せて偽のサーバーへ 1 ターン流し、サーバーが付けた ID が 2 回目の要求のアシスタントのツールの呼び出しとツールの結果の両方へそのまま戻ることを照合する。ID を落とすと、サーバーがツールの結果を呼び出しへ突き合わせられない。
  - 偽のサーバーは 3 つのドライバとも同じループバックの Kestrel で、応答の形は各社の公式の定義から作る（`ChatDriverSse`）。接続先は、OpenAI とローカル LLM は接続のエンドポイントの上書き、Anthropic は internal のクライアントの差し込み口で向ける。
  - mutation 実証済み：Chat Completions のストリームの `ToolCallId` を写さない・`BuildToolCalls` が ID を捨てる・履歴のツールの呼び出しの ID を変える・ツールの結果の ID を空にする、の 4 か所と Anthropic の対応する 3 か所のどれも赤。ストリームから ID を読む所は、この行だけが捕まえる。
