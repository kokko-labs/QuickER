# QuickER.Runtime.AspNetCore の詳細：クライアントの失敗の分類とバイナリ転送

索引は `src/QuickER.Runtime.AspNetCore/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## 届かない判定と結果不明の包み（クライアント）

- 分類の正本は `RemoteFailures.Classify` の 1 つで（Answered・NotSent・NoAnswer）、届かない判定 `RemoteConnectivity.IsUnreachable`（Answered でない）と、リモートの変更系の操作の包み（NoAnswer だけを `WriteOutcomeUnknownException` に包む）が同じ分類を読む。写しを作ると、判定が真なのに包まない・包んだのに判定が真の組ができる。
  - 包むのは Insert・Update・Delete・Save・SaveMany・無制限バイナリ列の書き込みと削除だけ。読み取り・名前付きクエリ・重複の事前チェックは包まない（読み直しで済む）。
  - 呼び出し元自身の取り消し・サーバーが答えた状態コード（400・404・409・422・500）は Answered で包まない。包みそのものと、包みを中に持つ `AggregateException` も Answered（2 回包まない・判定は偽）。
  - 何も送っていない失敗（接続を断られた・名前を解決できない・接続の試みの時間切れ）は NotSent で包まない。`HttpClient.Timeout` が接続の前に切れた形は、送った後の時間切れと見分けられないので NoAnswer（docs の既知の割り切り）。
- DB の例外の規則（直結の判定と 503 の判定が読む）は `src/QuickER.Runtime/CLAUDE.md`「届かない失敗と結果の分からない書き込み」。
- ガード：`RemoteTransportRemoteConnectivityRuntimeTests`（転送の行＝誤動作する HTTP サーバー・中継で起こした失敗と、組み立てた例外の判定の行）・`table:ConnectivityFailure`。

## クライアントの分類

- `SaveConflictException` はリモートでも復元する。409 の `RemoteError` へ `Reason` / `EntityType` / `Key` を載せ（SaveConflict 以外では null。欠落した旧ボディは `Unknown` へ退化）、クライアントが同じプロパティを持つ例外を組み直す。楽観排他の共通の骨格は `src/QuickER.Runtime/CLAUDE.md`「rowversion による楽観排他」
- リクエストは `ConcurrencyMode` を運ぶ（Mode の欠けた旧エンベロープは既定の Optimistic へ落ちる）。応答が運ぶ値は「保存の応答は列の値を運び位置で突き合わせる」
- フックが飛ばした操作（削除でない操作も、削除を飛ばした子も同じ）は、保存の応答の行（`RemoteSavedRow.Skipped`＝`RemoteSkippedOperation`：操作・理由・フックを呼んだ順）に載る。クライアントの確定（`RemoteSentGraph.Accept`）は `Deleted` の行だけを外すので、削除を飛ばした子は残る（直結と同じ）。`SaveResult.Skipped` はその順に並べて自分のエンティティを名指す（`HookTypeName` は運ばず null）
  - キーでなく位置で名指すのは、同じキーの子を削除して足し直し、挿入だけをフックが飛ばした保存で、削除した古い子と足した子をキーで見分けられないため（削除した古い子まで残る）。
  - ガード：`BackendParityRuntimeTests` のシナリオ `remote-replace-same-key-insert-skipped-drops-deleted-child`・`remote-replace-same-key-both-skipped-keeps-deleted-child`・`remote-replace-same-key-none-skipped-inserts-new-child`・`graph-remove-children-one-skipped-by-hook`・`remote-write-back-by-position`
- サーバーのフックが足した行は送ったグラフに位置が無いので、飛ばした操作の件数だけを `RemoteSaveResult.UnsentSkipped`（クライアントでは `SaveResult.UnsentSkippedCount`）で運ぶ。保存は確定しているので失敗と答えない：答えるとクライアントは送り直し、主キーをサーバーのフックが決める形では、送るたびに行が増える。
  - ガード：`SaveHookResentRowsTests`（主キーを決める所 × サーバーの実装先）・`SaveHookAddedRowsTests`・`SaveHookRemoteAdoSqlServerAddedRowsRuntimeTests`（SQL Server）・`RemoteSaveResponseClientTests`（`Save_SkippedOperation_IsReportedAndKeepsTheRow`・`Save_SkippedOperations_KeepTheOrderTheHooksWereCalledIn`）。
- 全件必須の保存（`SaveOptions.RequireAllOperations`）でフックが操作を断ったら、サーバーは `SaveNamingRowsAsync` が断った行を送ったグラフの位置で名指しし、HTTP 422 の `RemoteError`（Type `SaveRejected`・`Operation`・`Position`・理由）で答える。409 と同じく想定内の答えなので、ログにも `OnServerError` にも渡さない。クライアントは同じ位置の自分のエンティティを名指す `SaveOperationRejectedException` を組み直す（位置が範囲の外の 422 は `RemoteRepositoryException` のまま）。サーバーのフックが足した行は位置もキーも運ばず、例外の `Rejected` が null になり、型の名前・操作・理由だけを例外が持つ。OpenAPI の説明書は Save と SaveMany に 422 を宣言する。
- 保存がグラフを断る例外は `SaveRefusedException` だけで、文に型・キー・値の出る行を全部 `Rows` に持つ（投げる所が渡す。文の文字列から読み取らない）。サーバーは同じ `SaveNamingRowsAsync` で、`Rows` が全部クライアントの送った行のときだけ、理由の文と行の位置（`RemoteError.Positions`）を HTTP 422（Type `SaveRefused`）で返す。サーバーのフックが足した行が 1 つでもあれば決まった文だけを返し、理由はサーバーのログに警告で残す（`OnServerError` には渡さない）。`Rows` に入れ忘れると、サーバーの中だけの行のキーがクライアントへ漏れる。
  - ガード：`SaveHookResentRowsTests.Save_RefusedByTheServer_NamesOnlySentRows`・`SaveHookAddedRowsTests`・`SaveHookGridTests`・`parity:flow-diagram-graph-save-refusals`（断る文は `SaveRefusedException` で投げ、文に型の名前を出す行を一覧に渡す）。文に出る行が `Rows` にあることは、断りの答えを読む網（保存の順・フックの総当たり・早見表）が `SaveRefusalRows` で確かめる。
  - 全件必須のガード：実装先の一致のシナリオ `hook-require-all-*`（Remote・RemoteEfCoreOnly）・`RemoteSaveResponseClientTests`（`Save_SkippedOperation_IsReportedAndKeepsTheRow`・`Save_MismatchedRows_IsRefused`・`Save_Declined_IsRebuiltFromThePositions`）・`OpenApiDocumentDriftTests`（422 の宣言）。

クライアントの失敗分類で落としやすい 4 点。

- 成功ステータスなのに本文が期待した JSON でない応答も `RemoteRepositoryException` にする。`InvokeAsync` の成功パスが `JsonException` / `NotSupportedException` を包み直す。
  - 応答しているのが生成エンドポイントではない別物（プロキシやポータルの 200）で、実体は転送の失敗のため。素の `JsonException` では他のリモート失敗と同じ catch で拾えない。
  - JSON リテラル `null` の本文は正当な JSON で例外にならないため、明示チェックで同じ分類にする。クライアントの実体は private `InvokeCoreAsync(…, allowNullResult)` 1 本で、null が正当な結果の操作（GetById・単一戻り形・null 許容スカラー。内側の型の `?` サフィックスで振り分ける）だけが `InvokeNullableAsync` 経由になる。200＋`null` は従来どおり「該当行なし」で返す。
  - ガード：`RemoteTransportRemoteResponseBodyRuntimeTests`（両アーム）。
- VO 併用時は `ValueObjectValidationException` も同じ 2 フィルタ（成功パス／`ReadErrorAsync`）へ含める。`ValueObjectJsonConverter.Read` の `TVo.Create` 検証違反は JsonException で出ないため、含めないと素通りする。
- 失敗応答の本文を読めなかった理由も保全する。`ReadErrorAsync` が解析失敗の例外を `ToException` まで運び innerException へ載せる。「本文が RemoteError でなかった」と「message が空の RemoteError だった」を呼び出し側が区別できる。
- バイナリ転送は、エンドポイントが返す形の成功応答だけを成功にする（`HttpRemoteRepositoryCore.EnsureBinaryEndpointAnswered`）。
  - GET は 200 かつ Content-Type のメディア型が `application/octet-stream`（パラメータを除き大文字小文字を無視）。PUT / DELETE は 204。それ以外の 2xx は `RemoteRepositoryException`（ステータスと Content-Type を名指し）で、GET は宛先へ何も書かない。エンドポイントの答えでない 2xx は答えの来ない失敗なので、PUT / DELETE はそれを `WriteOutcomeUnknownException` に包んで投げる（上の「届かない判定と結果不明の包み（クライアント）」）。
  - エンドポイントの手前の別物（セッション切れをサインインページへ転送する認証プロキシ・何にでも 200 を返す中継）の 2xx を成功と読むと、GET はその HTML を blob として書いて true、PUT / DELETE はサーバーに届いていない書き込みで true になる。JSON と同じ理由。
  - HTTP の同期の blob のコピー（`HttpSyncServerSource` の `ISyncBinaryColumns`）も同じヘルパーを通る。
  - ガード：`BinaryColumnRemoteTransferResponseRuntimeTests`（転送するプロキシ・200 で答える中継 × GET / PUT / DELETE と JSON の対照）、`SyncSupportRemoteBinaryTransferResponseRuntimeTests`。

## バイナリ転送エンドポイント

JSON エンベロープ（POST+Base64）とは意図的に別形式の、第 2 形式の専用エンドポイント。`GenerateRemoteServices` かつ無制限バイナリ列の除外が効くときに追加する。
形は `GET/PUT/DELETE {prefix}/{エンティティ}/{列名}?id=`（キーは URL クエリ・本文は生 blob・`application/octet-stream`）。
無制限バイナリ列の除外の共通規則は `src/QuickER.Runtime/CLAUDE.md`「Stream アクセサ」を参照する。

### 応答の形

- GET は応答開始を最初の書き込みまで遅延するラッパーストリーム（`DeferredOctetStreamBody`）で、「false→404・true（空を含む）→200」を本文ストリーミングと両立させる。先に本文を書くと 404 に切り替えられないため。
  - 書き込み前の `FlushAsync` で応答を始めない。始めると行なしの 404 へ切り替えられない。
  - 同期の `Write` は応答の本文へ同期で書く。非同期を待って塞ぐと `AllowSynchronousIO` の禁止をすり抜ける（既定ではホストの規則どおり例外＝500）。
- PUT は成功 204・行なし 404・`Content-Length` 欠落（chunked）は 411・id 欠落/不正は 400（GET / DELETE も同じ）。DELETE は `Write(id,null)`＝NULL 化（0 バイト PUT＝空ボディと構造的に区別する）。
- 「行なし/NULL」の 404 には marker `RemoteError{Type:"NotFound"}` を載せ、クライアントで `false` へ畳むのはこの marker 付きだけにする。
  - 本文なしの素の 404（ベースアドレス/プレフィックス誤り・消えたルート・プロキシ自身の応答）は `RemoteRepositoryException(404)` として送出する。設定ミスが「データなし」に化けないため。
  - 判定は「本文を 1 度だけ読んで `Type` を見る」段階形で、解析失敗は例外側へ倒す。
- 411 にも、他の分類済み拒否と同じ `RemoteError{Type:"BadRequest"}` 本文を付ける。ボディのドレインは不要（早期 return のまま、3KB〜50MB の chunked すべてで 411 が正常に受信されることを実測で確認済み）。

### サイズ制限

- リクエストサイズ制限の解除はオプトインとする。`MapGeneratedRemoteEndpoints(access, prefix, exposeErrorDetails, bool allowUnboundedUploads = false)` の第 4 引数が true のときだけ、このエンドポイントへ `IRequestSizeLimitMetadata` メタデータ（`DisableRequestBodySizeLimit`）を付与する。
  - 既定 false ではホストの上限（Kestrel 既定 30MB）が効き、超過は 413。任意サイズの本文を受けるのは DoS 面のため認可併用を推奨する。`RouteGroupBuilder` で別値へ上書きできる。
  - フラグはマップ時に評価し、ハンドラ署名は変えない。バイナリブロックを持つ per-entity の `Map{X}Endpoints` だけが引数を受ける。
- 413 は宣言長の事前チェックで出す（`EffectiveRequestBodySizeLimit`）。書き込みは本文を読む前に宣言長ぶんの領域を確保する（SQLite の `zeroblob(宣言長)`）のに対し、ホストの上限は本文を読んだときにしか発火しないため、`Content-Length` を書き込み前に上限と突き合わせる。
- 上限の解除は feature でなくエンドポイントのメタデータで判別する。feature の `null` は「意図的な解除」と「feature を公開しないホスト（IIS アウトオブプロセス等）」の両方で起き、後者を「上限なし」と読むと、オプトインしていないエンドポイントで事前チェックが無言で消えるため。
  - 判定順：`IRequestSizeLimitMetadata` があればその値（`null`＝解除）→ feature の上限 → Kestrel 既定 30,000,000 のフォールバック。ホストが上限を全体解除していても、オプトインなしならこの既定が効く（安全側。docs 明記）。
- 解除側の取引：宣言長の検査も外れるため、本文を 1 バイトも送らずに宣言長ぶんの blob 先行確保を毎回させられる（確保はロールバックされるが I/O は消費する）。認可併用を推奨する理由。

### クライアントのアップロード

- 生成クライアントのアップロード（`UploadUnboundedBinaryColumnAsync`＝`Write{列}Async` と同期の blob のアップロード）は `Expect: 100-continue` を付ける。
  - 上限を超える宣言長では Kestrel が本文を読み捨てない（後始末の `ConsumeAsync` が `Http1ContentLengthMessageBody.OnReadStarting` で keep-alive を切って打ち切る）。本文の送信中に接続が閉じられ、遅れて届いた本文へのリセットで受信済みの 413 が捨てられる（Windows）。利用者には 413 の `RemoteRepositoryException` でなく `HttpRequestException` が届いていた（31MB では大半、4KB でも負荷時に起きる。実測）。
  - Expect があれば Kestrel は本文を読み始めるまで 100 Continue を送らず、HttpClient は 1024 バイトを超える本文を最終応答の前に送らずに接続を閉じる。
  - 待ち時間はハンドラーの `Expect100ContinueTimeout`（既定 1 秒・生成側では変えない。利用者は HttpClient ファクトリ版の登録で変えられる）で、過ぎると本文が送られて同じ競合が戻り得る。
  - JSON エンベロープの要求には付けない（毎回 1 往復増えるのに対し、30MB を超えるエンベロープは想定外）。
- アップロードの要求は生成クライアントが自分で作る（`new HttpRequestMessage`）ので、HttpClient の `DefaultRequestVersion` と `DefaultVersionPolicy` を要求の `Version` と `VersionPolicy` へ写す。HttpClient が自分で作る要求（JSON の `PostAsJsonAsync`・blob の読み取りと削除の `GetAsync`・`DeleteAsync`）は元からこの設定に従う。
  - 写さないと、利用者が HttpClient ファクトリ版の登録で HTTP/2 にしても、blob のアップロード（`Write{列}Async` と双方向同期の blob のアップロード）だけが HTTP/1.1 で出る（`HttpRequestMessage.Version` の既定は 1.1）。
  - 既定の HttpClient（1.1・`RequestVersionOrLower`）では要求の版が写す前と同じなので、HTTP/2 を設定しない利用者の振る舞いは変わらない。
  - 上限を超える宣言長の PUT は、HTTP/2 でも 413 の `RemoteRepositoryException` になる（HTTP/2 はストリームを接続と別に持つので、HTTP/1.1 の接続のリセットで最終応答が失われる形は起きない）。
  - HTTPS のサーバーが Kestrel の既定（HTTP/1.1 と HTTP/2）のままでも、HttpClient の設定（HTTP/2・`RequestVersionOrLower`）だけで ALPN が HTTP/2 に決まり、JSON の要求・blob の書き込みと読み取りが HTTP/2 で届く。HTTP/1.1 のクライアントは同じサーバーに HTTP/1.1 で届く。
  - ガード：`RemoteTransportRemoteAdoSqliteHostConfigurationRuntimeTests.Http2_BlobRoundTrips`（要求の版の作り方の行。HttpClient の設定だけで HTTP/2 にした行と、HTTPS で ALPN が HTTP/2 に決まる行で、JSON の要求・PUT・GET がどれも HTTP/2 でサーバーに届くことを記録で見る。ALPN が HTTP/1.1 に決まる対照の行は、どれも HTTP/1.1 で届く。証明書はテストの中で作る自己署名＝`TestHttpsCertificate`）と `RemoteTransportRemoteAdoSqliteHostConfigurationRuntimeTests.OversizedUpload_IsRefusedWith413`（版の作り方の全部の行で、上限超えの PUT がその版で届き、413 の `RemoteRepositoryException` になって blob を変えない）。
- クライアント（`Http{Entity}RemoteRepository`）は `ResponseHeadersRead`＋`CopyToAsync` で読み、Content-Length 付きの専用の本文 `ExactLengthContent`（`HttpRemoteRepositoryCore` の private な入れ子）で書く。非シークの Stream は送信前に `ArgumentException` で検証する。
- アップロードも Stream を `WithExactLength` 越しに読む。直結と同じ長さの契約で、違えば `ArgumentException`（ParamName=length）。HttpClient は送信中の `ArgumentException` を包まずにそのまま出す（包むのは `InvalidOperationException` と `IOException`）ので、取り出す処理は持たない。
- 長すぎる Stream は、宣言長の本文を送り終える前に断る。`ExactLengthStream` は宣言長に届く読み取りを返す前に 1 バイト先を読む（サーバーは宣言長の本文を受け取れば書き込みを確定するので、送り終えてからでは遅い）。長さちょうどの Stream ではその先読みが終端の 0 を見るだけで、呼び出し側の Stream から余分なバイトを読まない。直結のエンジンも同じ包みを使う。
- 本文は送るたびに新しく包む。HttpClient が転送に従って送り直すときは、シーク可能な Stream を最初の送信の開始位置へ戻す（`StreamContent` と同じ。戻さないと転送の先へ 0 バイトの本文を送って長さ違反になる）。シークできない Stream は 2 回送れず `HttpRequestException`。
- 渡された Stream の所有権は呼び出し側にあり、閉じも破棄もしない（直結エンジンと同じ）。本文 `ExactLengthContent` は Stream を破棄しない。`StreamContent` へ呼び出し側の Stream を渡すための非クローズのラッパー `NonClosingStream`（Core パッケージ収載・Dispose/DisposeAsync だけ無視して他は委譲）は、公開の型として残る。
- キー直列化は `RemoteJson.Options`（VO 内包値）を URL エンコードし、サーバーが同設定で復元する。クライアント固定部（`FormatKeyForQuery`・Download/Upload ヘルパー）は `HttpRemoteRepositoryCore` 基底（Core パッケージ収載）。
- `WithUnboundedBinary()`・`Query()`・生 SQL のリモート化はスコープ外。
- ガード：`BinaryColumnRemoteAdoSqliteRuntimeTests` の 9b（`Stream_Put_WithoutOptIn_IsRejectedByDefaultRequestSizeLimit`＝生成クライアントで 413 の `RemoteRepositoryException` だけを合格にする。テストのクライアントだけ待ち時間を 30 秒にして負荷に依らず決定的にし、プロセスで最初の 413 はサーバー側の JIT で閉じるのが遅れて競合が出にくいので、同じ 413 の経路を `Expect` 付きの素の PUT で先に 1 回通してから確かめる）、`BinaryColumnRemoteAdoSqliteLengthRuntimeTests`（`BinaryLengthMismatchCases` を実サーバーへ流して blob が変わらない・長さちょうどのシークできない Stream は読んだバイト数がちょうど・`WithExactLength` 単体の同期と非同期の両方・307 で送り直す本文が開始位置から読まれる）、`BinaryColumn{AdoSqlite,EfCoreSqlite,RemoteAdoSqlite}RuntimeTests`・`BinaryColumnInMemoryRuntimeTests`（リモートは HTTP 越しの往復/404 false/DELETE→NULL/空ボディ 0 バイト/送信前 length 例外/`allowUnboundedUploads: true` での 31MB 転送成功と既定での 413 拒否の対照。CI 常時実行）。
