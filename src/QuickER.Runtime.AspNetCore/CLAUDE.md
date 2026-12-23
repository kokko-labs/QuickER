# QuickER.Runtime.AspNetCore

リモートサービス生成（`GenerateRemoteServices`）の固定ランタイムとテンプレートの規則を置く。
サーバー側の固定部（`RemoteServerEngine` ほか）はこのパッケージが持つ。クライアント側の固定部は Core パッケージが持つので、ここにまとめて書く。
利用者向けの意味論（直列化・例外型の復元・400 分類・liveness・楽観排他の転送・RowState 確定・500 の詳細非公開・HttpClient の所有権と寿命・更新系のリトライ禁止・keyed 登録・バイナリ転送エンドポイント）は `docs/code-generation-remote.md`（.ja）の「リモートサービス」節が正本。
ここには実装の骨格と、壊すと静かに回帰する判断だけを書く。
Save フック・楽観排他・無制限バイナリの共通規則は `src/QuickER.Runtime/CLAUDE.md`「Save フック」「rowversion による楽観排他」「無制限バイナリ列の除外」を参照する。

## 構成と配布

- 転送方式は gRPC でなく HTTP+JSON とし、実証済みの JSON 資産を転用する（`EntityBaseCore.Clone` と同じ意味論の `RemoteJson.Options`＝VO コンバータ・RowState 込み・IgnoreCycles）。
  - `IgnoreReadOnlyProperties` は指定しない。クエリ転送エンベロープの匿名型が get-only で空 JSON になるため。
- CLI は `--generate-remote-services`。クライアント：`Http{Entity}RemoteRepository`（BCL の HttpClient のみ）を本体生成物へ同梱し、登録は `AddGeneratedHttpRemoteRepositories(baseAddress | HttpClient ファクトリ)`。名前付きクエリは実装方式に依らず全部転送メソッドにする。
- サーバー：`MapGeneratedRemoteEndpoints(access, prefix="/quicker")`（Minimal API・`POST {prefix}/{エンティティ}/{操作}`・`RouteGroupBuilder` を返し追加ポリシーを付与できる）を別ファイル `{ベース名}.RemoteServer.g.cs`（バケット RemoteServer）へ出す。ASP.NET Core の FrameworkReference が必須のため、本体へ連結しない。
- 固定部の置き場は 2 つに分かれる。
  - クライアント側の固定部（`RemoteJson` / `RemoteRepositoryException` / エンベロープ / `HttpRemoteRepositoryCore` 基底）は共有 infra で、Core パッケージへも収載する（BCL のみ＝依存ゼロ維持）。per-entity クライアントと DI 登録はスキーマ依存物として常に生成側。
  - サーバー側の固定部は、リクエスト読み取り・例外分類・応答書き込み・汎用 CRUD マッピング・バイナリ転送の補助を `RemoteServerEngine`（とトップレベル型 `RemoteBadRequestException` / `RemoteErrorDetailPolicy` / `DisableRequestBodySizeLimit` / `DeferredOctetStreamBody`）に切り出す。分割生成では `Runtime.AspNetCore.g.cs`、パッケージ参照モードでは `QuickER.Runtime.AspNetCore` が持つ（非分割インラインでは同じサーバーファイルへ同居）。
- per-entity 側は `RemoteServerEngine.` 修飾で呼ぶ。方言エンジン参照と同型で、モード間で per-entity 出力はテキスト不変。
- 共有ヘルパー `RemoteEntityGraph`（応答の収集・キー直列化・版プロパティ解決）は Core パッケージ収載の `public` 静的クラス。サーバーファイルは別プロジェクトへ置ける前提のため `internal` にできない。カスケードの走査はクライアント・サーバーとも `EntityBaseCore.EnumerateCascadeChildren` を使い、属性の走査を写さない。
- `PingAsync` は `HttpRemoteRepositoryCore` 基底に置く。直結実装と共有する契約に liveness の意味がないため、リモート面インターフェイスには出さない（呼ぶには具象 `Http{Entity}RemoteRepository` へキャストする）。
- ルートは定数 `RemotePaths`（`DefaultPrefix` = `"/quicker"`・`HealthRoute`）へ一本化し、サーバー既定値・クライアント・サンプルが同じ値を読む。
- BulkInsert・`Query()`・生 SQL はリモート面に無いため転送対象外（設計どおり）。
- ガード：`CrudParityRemoteAdoSqliteRuntimeTests`・`CrudParityRemoteEfCoreSqliteRuntimeTests`。

## 認可

- `MapGeneratedRemoteEndpoints` の第 1 引数 `RemoteAccess` は既定値なしの必須とする。全行の読み書き削除面の開放/保護を、誰も書いていない既定値に決めさせない（`exposeErrorDetails` / `allowUnboundedUploads` と同じ「危険は明示させる」文法）。
  - `RequireAuthorization` はグループ全体（health を含む）へ既定認可ポリシーを適用する。
  - `AllowAnonymous` はメタデータを付けない。`[AllowAnonymous]` を付けると、ホストの FallbackPolicy を弱体化させるため。
  - 未定義値はマップ時に `ArgumentOutOfRangeException`。
- ガード：`RemoteTransportRemoteAdoSqliteAccessRuntimeTests`（実 HTTP）。

## エンドポイントのマップ

- CRUD・保存・重複事前チェック・バイナリ転送・同期エンドポイントのマップは、エンジンのジェネリックメソッドへ集約している。
  - per-entity の `Map{E}Endpoints` は `MapCrud<TEntity,TKey,TRepository>(group, ルート名)` を 1 回呼び、バイナリ列ごとに `MapBinaryColumn<TKey>(group, ルート, allowUnbounded, read/write デリゲート)` を呼ぶ。
  - キー復元はハンドラのラムダ内に置く。不正な `?id=` の 400 分類・411 の判定位置・DELETE=`write(null)` の構造を変えないため。
  - 同期は `MapSyncEndpoints` 系で、エンジンでなく生成側 `GeneratedRemoteEndpoints` の private ジェネリックメソッド（スキーマ依存ファイル在住）。`SyncPage` は版なしテーブルへの張り分けを per-entity 側の呼び分けで維持する。
  - 名前付きクエリのエンドポイントだけが per-entity のまま。
  - `{E}CheckUniquenessRequest` record は、既存 `RemoteEntityRequest<TEntity>` と完全同型のため持たない（private record なので公開 API 非破壊・ワイヤ互換）。
  - `RequireSyncSources` は `(Type, string)[]` の表と固定 foreach で書く。素の `Type[]` にしないのは、例外メッセージの型名表記（`int` 等の C# キーワード形）をテストが固定しており、実行時導出だと `Int32` に化けるため。報告名は生成時に書き下ろす。
- DI 解決も per-entity 側は `RemoteServerEngine.Repository<T>(context)` 経由に統一する。
- mutation 実証済み。

## 500 の詳細非公開とサーバーエラーのフック

- `OnServerError` の partial 契約はアセンブリを跨げないため、メタデータ経由で繋ぐ。
  - 生成側 `GeneratedRemoteEndpoints` が `RaiseServerError`（メソッドグループ。partial 未実装でも実在する）を `RemoteErrorDetailPolicy(exposeErrorDetails, RaiseServerError)` としてグループのメタデータに載せ、エンジンの `WriteServerErrorAsync` がそこから呼び出す。
  - エンドポイント不一致時は「隠す＋フックなし」の安全側既定にする。
- 500 の詳細非公開スイッチも同じメタデータに乗る。ハンドラの署名は変えず、同一プロセスの複数グループが独立する。
- 500 を書く分類の catch は共通ヘルパー `WriteServerErrorAsync(context, ex)`（ログ→フック→本文の 3 手順を 1 箇所へ）を呼ぶだけにする。500 のフックの例外は隔離して別の 1 件として記録し、本文は必ず書く。
- 400/409/422 はスイッチの影響を受けない。400/409/422 ではログも `OnServerError` も呼ばない（両者は 500 専用）。
- 応答書き込みは共通ヘルパー `WriteErrorAsync(context, statusCode, type, message, conflict?, correlationId?)` へ集約する。
- ガード：`RemoteTransportRemoteAdoSqliteErrorDetailRuntimeTests`（500 の非公開/透過・相関 ID のログ突き合わせ・400/409 の対照・旧ボディ退化・バイナリ経路）。

## DB を使えない失敗の 503

- サーバーの失敗のうち、DB を使えなかったものは 500 の代わりに 503 で答える。判定は `IsDatabaseUnavailable` の 1 か所（`WriteServerErrorAsync` が呼ぶ）で、サーバー自身のリポジトリが投げた `WriteOutcomeUnknownException` か、例外の連鎖に DB の例外（`DbException`）を含み `RemoteConnectivity.IsUnreachable` が真の失敗。
  - 503 も 500 と同じ 1 か所で書き、ログ・`OnServerError`・`exposeErrorDetails`・相関 ID の扱いは 500 と同じ。隠すときの固定文は `The database is unavailable.`。
  - DB の例外を含まない網の失敗（フックや手書きの partial が呼んだ HTTP）は 500 のまま。届かない判定だけで 503 にすると、サーバーの不具合が一時的な停止に見えて、クライアントが書き込みを結果不明として扱う。
  - 要求のタイムアウトは 504 のまま（「切断とタイムアウト」）。OpenAPI の説明書は全操作に 503 の `RemoteError` を載せる。
- クライアントは 503 を、ゲートウェイの 502・503・504 と同じく答えが来なかったものとして分類する（`RemoteFailures.Classify` の NoAnswer）。読み取りは `IsUnreachable` が真の `RemoteRepositoryException`、変更系の操作は `WriteOutcomeUnknownException`（次の節）。
- ガード：`table:DatabaseConnectivity`（リモートの行＝サーバーの実装先 × 起こし方 × 操作で 503・包み・ログ・`OnServerError` を見る。起こし方 `ServerNetworkFailure` の行は 500 のまま）・`OpenApiDocumentDriftTests`（503 の宣言）。

## 届かない判定と結果不明の包み（クライアント）

- 分類の正本は `RemoteFailures.Classify` の 1 つで（Answered・NotSent・NoAnswer）、届かない判定 `RemoteConnectivity.IsUnreachable`（Answered でない）と、リモートの変更系の操作の包み（NoAnswer だけを `WriteOutcomeUnknownException` に包む）が同じ分類を読む。写しを作ると、判定が真なのに包まない・包んだのに判定が真の組ができる。
  - 包むのは Insert・Update・Delete・Save・SaveMany・無制限バイナリ列の書き込みと削除だけ。読み取り・名前付きクエリ・重複の事前チェックは包まない（読み直しで済む）。
  - 呼び出し元自身の取り消し・サーバーが答えた状態コード（400・404・409・422・500）は Answered で包まない。包みそのものと、包みを中に持つ `AggregateException` も Answered（2 回包まない・判定は偽）。
  - 何も送っていない失敗（接続を断られた・名前を解決できない・接続の試みの時間切れ）は NotSent で包まない。`HttpClient.Timeout` が接続の前に切れた形は、送った後の時間切れと見分けられないので NoAnswer（docs の既知の割り切り）。
- DB の例外の規則（直結の判定と 503 の判定が読む）は `src/QuickER.Runtime/CLAUDE.md`「届かない失敗と結果の分からない書き込み」。
- ガード：`RemoteTransportRemoteConnectivityRuntimeTests`（転送の行＝誤動作する HTTP サーバー・中継で起こした失敗と、組み立てた例外の判定の行）・`table:ConnectivityFailure`。

## クライアントの分類

- `SaveConflictException` はリモートでも復元する。409 の `RemoteError` へ `Reason` / `EntityType` / `Key` を載せ（この 3 つは SaveConflict 以外では null。欠落した旧ボディは `Unknown` へ退化）、クライアントが同じプロパティを持つ例外を組み直す。楽観排他の共通の骨格は `src/QuickER.Runtime/CLAUDE.md`「rowversion による楽観排他」
- リクエストは `ConcurrencyMode` を運ぶ（Mode の欠けた旧エンベロープは既定の Optimistic へ落ちる）。Insert / Update / Save の応答は書き込んだ行の列の値（版を含む）を運び、クライアントが共有ヘルパー `RemoteEntityGraph` で書き戻す（次の節「保存の応答は列の値を運び位置で突き合わせる」）
- フックが飛ばした行は、保存の応答の `RemoteSaveResult.SkippedRows`（次の項目）が送ったグラフの位置で名指しする（削除でない行も、削除を飛ばした子も同じ）。削除でない飛ばした行は `Saved` の位置も null にし、変更の残った行（削除した行・飛ばした行）の値は `Unsaved` が運ぶ。クライアントの `AcceptChanges` は `SkippedRows` が名指した行（`SkippedEntities`）を `MarkUnchanged` せず、削除を飛ばした子をコレクションに残す（直結と同じく未保存のまま残る）。`Saved` の null は値を書き戻さないだけで、行の状態の判定には使わない
  - キーでなく位置で名指すのは、同じキーの子を削除して足し直し、挿入だけをフックが飛ばした保存で、削除した古い子と足した子をキーで見分けられないため（キーで名指すと、削除した古い子までコレクションに残る。直結は外す）。
  - ガード：`BackendParityRuntimeTests` のシナリオ `remote-replace-same-key-insert-skipped-drops-deleted-child`・`remote-replace-same-key-both-skipped-keeps-deleted-child`・`remote-replace-same-key-none-skipped-inserts-new-child`・`graph-remove-children-one-skipped-by-hook`・`remote-write-back-by-position`
- フックが飛ばした操作の報告（`SaveResult.Skipped`）は、保存の応答の `RemoteSaveResult.SkippedRows`（`RemoteSkippedRow`＝送ったグラフの `CollectAllRows` の並びの位置・操作・理由）が運ぶ。サーバーは `RemoteEntityGraph.SkippedRowsOf` で直結の `SaveResult` の飛ばしをグラフの位置へ写し、クライアントは `MatchSkippedRows` で自分のエンティティへ戻す（`HookTypeName` は運ばず null）。欄が無い応答と、位置が送った行の外か 2 回名指す応答は、名指しの `InvalidOperationException`（生成し直す案内）で断る。
- 全件必須の保存（`SaveOptions.RequireAllOperations`）でフックが操作を断ったら、サーバーは `SaveNamingRejectedRowAsync` が断った行を送ったグラフの位置で名指しし、HTTP 422 の `RemoteError`（Type `SaveRejected`・`Operation`・`Position`・理由）で答える。409 と同じく想定内の答えなので、ログにも `OnServerError` にも渡さない。クライアントは同じ位置の自分のエンティティを名指す `SaveOperationRejectedException` を組み直す（形が合わない 422 は `RemoteRepositoryException` のまま）。OpenAPI の説明書は Save と SaveMany に 422 を宣言する。
  - ガード：実装先の一致のシナリオ `hook-require-all-*`（Remote・RemoteEfCoreOnly）・`RemoteSaveResponseClientTests`（`Save_SkippedRows_ReportsTheSkipAndKeepsTheRow`・`Save_MismatchedSkippedRows_IsRefused`）・`OpenApiDocumentDriftTests`（422 の宣言）。

クライアントの失敗分類で落としやすい 4 点。

- 成功ステータスなのに本文が期待した JSON でない応答も `RemoteRepositoryException` にする。`InvokeAsync` の成功パスが `JsonException` / `NotSupportedException` を包み直す。
  - 応答しているのが生成エンドポイントではない別物（プロキシやポータルの 200）で、実体は転送の失敗のため。素の `JsonException` では他のリモート失敗と同じ catch で拾えない。
  - JSON リテラル `null` の本文は正当な JSON で例外にならないため、明示チェックで同じ分類にする。クライアントの実体は private `InvokeCoreAsync(…, allowNullResult)` 1 本で、null が正当な結果の操作（GetById・単一戻り形・null 許容スカラー。内側の型の `?` サフィックスで振り分ける）だけが `InvokeNullableAsync` 経由になる。200＋`null` は従来どおり「該当行なし」で返す。
  - ガード：`RemoteTransportRemoteResponseBodyRuntimeTests`（両アーム）。
- VO 併用時は `ValueObjectValidationException` も同じ 2 フィルタ（成功パス／`ReadErrorAsync`）へ含める。`ValueObjectJsonConverter.Read` の `TVo.Create` 検証違反は JsonException で出ないため、含めないと素通りする。
- 失敗応答の本文を読めなかった理由も保全する。`ReadErrorAsync` が解析失敗の例外を `ToException` まで運び innerException へ載せる。「本文が RemoteError でなかった」と「message が空の RemoteError だった」を呼び出し側が区別できる。
- バイナリ転送は、エンドポイントが返す形の成功応答だけを成功にする（`HttpRemoteRepositoryCore.EnsureBinaryEndpointAnswered`）。
  - GET は 200 かつ Content-Type のメディア型が `application/octet-stream`（パラメータを除き大文字小文字を無視）。PUT / DELETE は 204。それ以外の 2xx は `RemoteRepositoryException`（ステータスと Content-Type を名指し）で、GET は宛先へ何も書かない。エンドポイントの答えでない 2xx は答えの来ない失敗なので、PUT / DELETE はそれを `WriteOutcomeUnknownException` に包んで投げる（下の「届かない判定と結果不明の包み（クライアント）」）。
  - エンドポイントの手前の別物（セッション切れをサインインページへ転送する認証プロキシ・何にでも 200 を返す中継）の 2xx を成功と読むと、GET はその HTML を blob として書いて true、PUT / DELETE はサーバーに届いていない書き込みで true になる。JSON と同じ理由。
  - HTTP の同期の blob のコピー（`HttpSyncServerSource` の `ISyncBinaryColumns`）も同じヘルパーを通る。
  - ガード：`BinaryColumnRemoteTransferResponseRuntimeTests`（転送するプロキシ・200 で答える中継 × GET / PUT / DELETE と JSON の対照）、`SyncSupportRemoteBinaryTransferResponseRuntimeTests`。mutation 実証済み。

## 400 の分類

- 境界は「`ReadRequestAsync` と `ParseKeyFromQuery` の 2 関数内の失敗」で、内部マーカー `RemoteBadRequestException` に包み直して `ClassifyFailuresAsync` が catch する（例外型の列挙をしない）。
- 分類の catch の並びは `ClassifyFailuresAsync` の 1 か所だけにする。`ExecuteAsync` と blob の 3 executor（Download / Upload / Delete）は、本体をこれへ渡すだけ。
- 必須フィールド欠落も 400 にする。
  - エンベロープは positional record のため `{}` は Entity / Entities / 参照型キーが既定の null のまま通り、リポジトリ奥の null 引数例外＝500＋ログ＋フックに化けるため。
  - 共有ヘルパー `Required<T>(T? value, string name)`（無制約ジェネリック＝値型キーは素通し）を、Insert / Update / Save / SaveMany の Entity・SaveMany の Entities・GetById / Delete の Id へ適用する。
  - per-entity のマップを組み立てるモデルビルダー側（`CSharpGenerationModelBuilder.Remote.cs`）も同じ規則で、重複事前チェック（CheckUniqueness）の entity と名前付きクエリの参照型パラメータ（VO・string・`IReadOnlyList<T>`）を包む。判定は `QueryPayloadParameter.IsReferenceType`（列由来は `IsUnderlyingReferenceType`、VO・トークン由来は `CSharpTypeInfo.IsReferenceType`）。
- リスト内 null 要素は 400 にしない。3 実装先の SaveAsync がいずれも `entity is not null` で除外しており、直結の契約どおり黙って無視するのが正。応答収集側（`CollectSkipped`）の null ガードで NRE→500 を塞ぐ。
- 未定義の `ConcurrencyMode` 値も 400 にする。enum は JSON で任意の数値を受けるため、Update / Save / SaveMany の 3 ハンドラが `ValidatedMode` で `Enum.IsDefined` 検証する（素通しすると版チェックが黙って無効化される）。
- 名前付きクエリのページング引数も 400 にする（`ValidatedPaging(take, skip)`）。`take<=0` / `skip<0` はクエリパイプラインが `ArgumentOutOfRangeException` で拒否する値で、素通しすると呼び出し側の不備が 500＋ログ＋フックに化ける。2 つは常に対で出るので、まとめて 1 回検証する。
  - 生成クライアントはこの 400 を出さない。ページング付きの転送メソッドは先頭で直結と同じ例外（`ArgumentOutOfRangeException`・順序は Skip→Take・ParamName は `SqlQuery.Skip/Take` の引数名 `count`・文言も同一）で弾き、HTTP を投げない。
  - クライアントの Insert / Update / Save / SaveMany / CheckUniqueness も入口で `ArgumentNullException.ThrowIfNull` を通し、SaveMany のリスト内 null 要素は送信前のガードと保存後の RowState 確定で飛ばす。例外型・パラメータ名まで直結（ADO / EF Core / InMemory）と一致させるのが契約の一部で、実装を差し替えても catch が変わらない。
  - 文言の複製は `_05_QueryPipeline` とモデルビルダーの 2 箇所になるため、一致はパリティテスト（RemoteService 22）が固定する。サーバー側 400 は手書きクライアント向けの防御として残し、素の HttpClient での 400 は RemoteService 21 が見る。
- Kestrel の `BadHttpRequestException` はステータスを素通しする（ボディサイズ超過の 413 を 500 に化けさせないため）。
- JSON でない Content-Type の要求は 400 にならず、ルーティングが本文なしの 415 で断る（ハンドラへ届かない）。エンドポイントの受け付ける型のメタデータ（`MapJsonOperation` の `Accepts`）が判定の出どころで、同じメタデータが OpenAPI の説明書の `requestBody` になる。`Accepts` を外すと説明書の全操作から `requestBody` が消え、`*/*` を足すと説明書の受け付ける型が弱まるので、415 のまま docs に書く。Content-Type の見出しの無い要求はハンドラまで届き、`ReadRequestAsync` の読み取りの失敗として 400 になる。
  - ガード：`RemoteServiceRuntimeTestsBase.UninterpretableBody_IsRefused`（行 `text-plain`・`no-content-type`。不正 JSON・空の本文の行と同じ表で、どの行も断った要求が行を作らないことを見る）。

## 切断とタイムアウト

### 開始済みの応答

- 分類 catch は `when (!Response.HasStarted)` で守る。応答が書き出し始めたあとの失敗ではステータスを変えられず、エラー本文を書くと部分応答へ継ぎ足しになるため。
- 開始済み用の `catch (Exception)` を 1 本持ち、`LogServerError` だけ通して rethrow する。ホストが接続を中断するので、クライアントには破損応答でなく切断が見える。
  - `OnServerError` は 500 応答の拡張点なので、500 を出さないこの経路では呼ばない。
  - blob 側は本文をストリーミングする分、開始済みで落ちやすい。この 1 本が無いと失敗が痕跡を残さず消える。

### 本文の途中の切断

Kestrel は本文の読み取りの例外を先に投げ、`RequestAborted` は後からスレッドプールで立てる（`HttpProtocol.CancelRequestAbortedToken` が `ServiceContext.Scheduler.Schedule` へ予約する。RST はさらに `SocketConnection.FireConnectionClosed` の予約を挟む）。
「トークンが立っているか」だけで判定すると、混んだ機械（CI）では切断が 400 / 500 に化ける（アップロードの RST は 500＋ログ＋フック）。
そのため `ClassifyFailuresAsync` は、タイミングに依存しないよう次の順で判定する。

1. `BadHttpRequestException` を最初に、運んできたステータスのまま返す。
   - FIN（本文が宣言長より前に終わった）は、本文の読み取りが本文の終わりを先に見れば Kestrel 自身の分類どおり 400。Kestrel は例外を投げる前に応答の側を自分で閉じる（`Http1MessageBody.ThrowUnexpectedEndOfRequestContent`）ので、400 は記録に残るだけで回線には出ない（半閉じのクライアントも 0 バイト。実測）。
   - FIN でも Kestrel は `RequestAborted` を立てる（実 Kestrel で確認）。読み取りがトークンを先に見ると（トークンが立った後に読み取りを始めた・待機中の読み取りで取り消しが勝った）`OperationCanceledException` で終わり、手順 2 の切断として扱われる（無応答・StatusCode は 200 のまま）。
   - どちらでも回線は 0 バイトで、ログ・フック・ホストへの中断依頼は出ず、ホストの記録（Hosting の Request finished）は 499。差が見えるのはエンドポイントの後で `Response.StatusCode` を読むミドルウェアだけで、例外から FIN 由来の取り消しを見分ける手段が無いので製品では区別しない。
2. 切断（`IsClientDisconnect`＝例外の連鎖に `ConnectionResetException` か `ConnectionAbortedException` がある、または `RequestAborted` が立っている間の `OperationCanceledException` / `IOException`）は無応答にする。
   - ログもフックも出さず、ホストがまだ知らなければ `context.Abort()` で知らせる（`AbandonConnection`）。知らせないと、エンドポイントが先に返ったとき Kestrel が本文の自動読み捨てを試み、RST が残した読み手で失敗して `RequestBodyDrainBodyReaderInvalidState` を Error で出す（`Http1MessageBody.OnConsumeAsync`）。
   - トークンが立っていれば知らせない（`ApplicationAbortedConnection` の Information ログを毎回出さない）。
   - `ConnectionAbortedException` を含めるのは、MinRequestBodyDataRate 違反などで Kestrel 自身が接続を中断した要求も応答を届けられない点は同じだから。トークンが立つ前に届いても 500＋ログ＋フックにしない（誤った警報を出さない）。
   - 切断として扱った要求は Debug で 1 行だけ記録する（`LogClientDisconnect`）。
3. 分類した応答の書き込みは catch の外で 1 回だけ行い、切断で失敗したら黙って終える（書いている最中にトークンが立つと `WriteAsJsonAsync` が `OperationCanceledException` を投げる）。`ReadRequestAsync` も切断（同じ判定）なら `RemoteBadRequestException` に包まない。

- 既知の残余：`ConnectionResetException` を使わないホスト（HTTP.sys 等）では、トークンより先に別の `IOException` が届くと 400 / 500 になり得る（Kestrel と IIS は `ConnectionResetException`）。HTTP/2 のストリームのリセットは型を持たない `IOException`（InnerException なし）で来るので、HTTP/2 では時期への依存が残る。見送りで、docs の既知の限界に書く。
- ガード：`RemoteTransportRemoteServerEngineRuntimeTests` の `Json_` / `Upload_ClientDisconnectsMidBody_IsNotAnsweredAsFault`（生ソケットで FIN / RST × JSON / アップロード × トークンの時期。要求の寿命の機能を差し替えて「分類まで立たない」〔Late〕「分類の前に立ちホストも知っている」〔Early〕を決め、実 Kestrel のままの 2 通りを持つ。全ケースで回線 0 バイト・Error のログ 0・OnServerError のフック 0 を厳密に表明する）。`RemoteTransportRemoteAdoSqliteHostConfigurationRuntimeTests` の HTTP/2 のケースは、トークンが立っている間の緑を固定するだけで、決定的な赤は作らない。mutation 実証済み。

### 要求のタイムアウト

- ホストの要求のタイムアウトは切断と取り違えない。`ClassifyFailuresAsync` は、切断の catch より前で `IHttpRequestTimeoutFeature.RequestTimeoutToken`（`RequestTimeouts` が置く。要求のトークンより先に立つ）を見て、時間切れなら失敗を `OperationCanceledException` としてミドルウェアへ返す（取り消し以外の型は内側に包む）。ミドルウェアが 504 で答える。
  - 切断として飲み込むと、JSON は空の 200、アップロードは応答なしで終わる。判定を要求のトークンで行うと、本文の読み取りの例外が先に来る形で時期に依存する。
  - ほかのミドルウェアの連結トークンは見分けられない（docs の既知の限界）。
  - アップロードの時間切れで Kestrel が本文の読み捨ての失敗を Error で 1 件記録するのはエンジンの外の後始末で、504 は届く。`context.Abort()` で消すと 504 が届かなくなるので採らない。
- 要求のトークンが立った後の DB の例外（`System.Data.Common.DbException`）も切断に数える。SqlClient は取り消しを `SqlException` で報告するため。それ以外の型は、クライアントがいなくなっていても 500＋ログ＋フックのままにする（遅い経路の本物の不具合を隠さない）。
- アップロードの本文は前進専用の包み（`ForwardOnlyRequestBody`）で渡す。`EnableBuffering` のホストでは本文がシーク可能になり、バッファした分だけの長さが宣言長と食い違ってすべて 500 になるため。
- バイナリの PUT は `?id=` のキーを 411 / 413 の検査より先に読む。
- ガード：`RemoteTransportRemoteAdoSqliteHostConfigurationRuntimeTests`（RequestTimeouts の止まった PUT・遅い Save の 504・EnableBuffering 3 通り・投げるフック・キーの 2 件・HTTP/2）、`RemoteTransportRemoteAdoSqlServerRuntimeTests`（実 SQL Server でクエリ中の取り消し＝Debug 1 件だけ。対照＝取り消しと重なった DB でない失敗、取り消していない DB のエラーは Error＋フック）、`RemoteTransportRemoteServerEngineRuntimeTests` の「サーバーのタイムアウトは、要求のトークンが立っていなくても…」、`BinaryColumnRemoteAdoSqliteRuntimeTests` の 9c（上限超え＋読めないキーは 400）。mutation 実証済み。

## 保存の応答は列の値を運び位置で突き合わせる

- Insert / Update の応答（`RemoteInsertResult` / `RemoteUpdateResult` の `Values`）と Save / SaveMany の応答（`RemoteSaveResult.Saved`）が、サーバーのエンティティが保存の後に持つ `[Column]` の値を運ぶ（`RemoteEntityGraph.ReadColumnValues` / `WriteColumnValues`、`RemoteJson.Options`）。
  - 主キー・版を含み、`[UnboundedBinaryColumn]` は除く（クライアントの更新のガードと整合する）。
  - これで、サーバー側の Save フックが書いた値と、EF Core のサーバーが読み戻した値（採番列・計算列）がクライアントへ届く。
- Save の値はキーでなく位置で照合する。
  - 並びは `RemoteEntityGraph.CollectSaveRows`（削除されていない行と null の要素を飛ばしてカスケードの順にたどる）1 つが決める。
  - サーバーは、リポジトリを呼ぶ前に受け取ったグラフで一覧を作り、保存の後に `ReadSavedValues` で読む。クライアントの `MatchSavedValues` は送ったグラフで同じ一覧を作る。
  - 保存の後にたどると、保存がコレクションを変える分（削除した子を外す・EF Core の fix-up が追跡中の子を親のコレクションへ入れる）だけ数がずれる。自己参照の親と子を別々の根で保存すると、EF Core のサーバーで値が 1 行も戻らなかった。
  - フックが飛ばした行は null で、クライアントはその行を飛ばした行として扱う。
- 飛ばした行と削除した行の値は `RemoteSaveResult.Unsaved`（位置でない init プロパティ＝コンストラクタの署名を変えない）が運ぶ。
  - 並びは `RemoteEntityGraph.CollectAllRows`（行の状態と保存のカスケードの指定に依らず、カスケードの子をすべてたどる）で、保存の後も変更を持つ行（削除した行・フックが飛ばした行）だけ値、ほかは null。
  - 削除した子を残った親のコレクションから外す共通規則と、サーバーが残った Removed の子を「飛ばした行」として応答に載せる処理（`RemoteEntityGraph.CollectSkipped`）は `src/QuickER.Runtime/CLAUDE.md`「削除した子の外れ方」を参照する。
- クライアントは `Saved` の値の後に `Unsaved` の値を、`RowState` を変えずに書き戻す。
- 版は列の値（`Values`・`Saved`）だけが運ぶ（版だけを運ぶ別の欄は持たない）。位置で照合するので、フックが主キーを変えた行にも版が届く。
- 値の欄が無い応答（Insert の `Values`・成功した Update の `Values`・Save の `Saved`・`Unsaved`）と、`Saved`・`Unsaved` の数が送った行の数と合わない応答は、別の版の QuickER で生成したサーバーの応答として、名指しの `InvalidOperationException`（`RemoteEntityGraph.MismatchedResponse`＝生成し直す案内の英文）で断る。保存はサーバーでコミット済みだが、値を捨てて確定すると版が書き戻らず、次の保存が偽の競合になる。サーバーとクライアントは同じ版の QuickER で生成する（以前の版との互換の経路は持たない）。
  - ガード：基底の版の書き戻しのシナリオ（`ConcurrencyRuntimeTestsBase` のテスト 1・10・11）をリモートの派生 5 つ（サーバーはインメモリ・QuickER 版 SQL Server・EF Core SQL Server）が流す（列の値から版を抜くと赤）。断る形は `RemoteSaveResponseClientTests`（`Responses_WithoutValues_AreRefused`・`Save_MismatchedValueCount_IsRefused`・`Save_MismatchedUnsavedCount_IsRefused`）。
- ガード：実装先の一致のシナリオ `remote-save-writes-back-hook-values`・`remote-write-back-by-position`（Remote・RemoteEfCoreOnly）、`IdentityColumnRemoteEfCoreSqlServerRuntimeTests`（EF Core のサーバー・実 SQL Server の採番列が Insert / Save / Update で戻る・Docker）、`RemoteSaveResponseClientTests`（応答を差し替えた HTTP）、`EditModelSaveRuntimeTestsBase` の Before フックのシナリオ（リモートの派生でも流す）、`h3-edit-then-skip-*`・`hook-edit-then-continue-delete`（Remote・RemoteEfCoreOnly の slots）。mutation 実証済み。
- `CollectSaveRows` が削除行を飛ばさないようにしても緑のまま（両側が同じ関数で並びを作るので食い違わない）。サーバーの一覧を保存の後に作っても緑のまま（EF Core の保存が渡したエンティティのナビゲーションを元へ戻すため）。保存の前に作る形は二重の守りとして残す。

## DateTime は Kind を落として運ぶ

- `RemoteJson.Options` は、入れ子の非公開の変換器 `KindlessDateTimeConverter` で DateTime を時差も `Z` も付けない往復書式で書き、tick を保って `DateTimeKind.Unspecified` で読む。DateTime? と配列は System.Text.Json が同じ変換器で扱い、値オブジェクトの中の DateTime は `ValueObjectJsonConverter` が同じ設定で書くので同じに運ぶ。DateTimeOffset には当てない（時差ごと運ぶ）。登録は値オブジェクトの有無の 2 つの枝（`_06_RemoteSaveInfraAndDI.scriban`）の両方にある。公開 API の面は変えない。
  - CRUD・保存の応答・URL のキー・名前付きクエリの引数・双方向同期の HTTP の差分ソース（`HttpSyncServerSource` は `HttpRemoteRepositoryCore` を継ぐ）が、どれもこの設定を通る。
  - 理由：System.Text.Json の既定は Local の値を書いた側の時差つきで書き、読む側の時差の Local へ換算して読む。クライアントとサーバーの時差が違うと保存される時刻がずれ、暦の両端の Local の値は範囲の外へ出て 400 になる（値のプールの正本の区切りで、実装先どうしの一致の値の幅＝暦の最初の Local がリモートで 400 になって見つけた）。DB の実装先は DateTime を Unspecified で読み戻す（docs のインメモリの節）ので、転送も同じ形にそろえた。
  - 変換器は時差つきの文字列を書かない。読むときに時差つきの文字列（この変換器が書かない形）が来たら既定の規則で読み、`Z` つきの文字列は tick を保って Unspecified で読む。
- ガード：`CodegenCaseTests` の行 `exec-remote-json-datetime-travels-without-kind`・`exec-remote-json-datetime-travels-without-kind-value-objects`（生成した `RemoteJson.Options` で、Local・Utc・Unspecified と暦の両端の DateTime・DateTime?・配列・値オブジェクトを書いて読み、時差の文字が無い・tick が同じ・Kind が Unspecified。この機の時差に依らない）・実装先どうしの一致の値の幅（`GeneratedRuntime/ParityValues`＝暦の端 × Kind をリモートの実装先でも流す）。mutation 実証済み（書く側の Kind の落としを外す・読む側の Kind の落としを外す・値オブジェクトありの枝の登録を外す・値オブジェクトなしの枝の登録を外す、の各回で対応する行が赤）。

## 列挙は宣言どおりの名前だけで運び、計算プロパティは運ばない

- `RemoteJson.Options` は、入れ子の非公開の変換器 `DeclaredNameEnumConverterFactory` で列挙を宣言どおりの名前で書き、宣言どおりの名前（序数で一致）だけを読む。数・数の文字列・大文字小文字の違い・前後の空白・カンマ区切りの組み合わせ・空・null・知らない名前は `JsonException`（サーバーは本文の読み取りの失敗＝400）。列挙に無い値は書かない（生成クライアントは送る前に `ConcurrencyModes.Validated` で断る）。登録は値オブジェクトの有無の 2 つの枝（`_06_RemoteSaveInfraAndDI.scriban`）の両方にある。公開 API の面は変えない。
  - 通信を渡る列挙は `RowState`（エンティティ）と `ConcurrencyMode`（更新・保存の要求）の 2 つだけ（2026-12-01 に通信の型から推移的に確かめた。同期の HTTP が運ぶのもエンティティの RowState だけ）。`RemoteError.Reason` は元から文字列。
  - 理由：数で運ぶと列挙の並び順が契約になる。System.Text.Json の文字列の変換器（`JsonStringEnumConverter`）は数を断る設定でも、大文字小文字の違い・前後の空白と、Flags でない列挙のカンマ区切りの組み合わせを読み、RowState の `"Unchanged, Updated"` が 1|2＝`Removed` に読める（手書きのクライアントの打ち間違いが削除になる）。
  - `ValidatedMode`（未定義の `ConcurrencyMode` を 400 にする）は、JSON からは届かなくなったが防御として残す。
  - `EntityBaseCore.ToJson`・`Clone` の設定は列挙を数のまま書く（通信の契約でない）。
- `EntityBaseCore` の計算で出すだけのプロパティ（`IsAdded`・`IsUpdated`・`IsRemoved`・`HasChanges`・`DisplayName`）は `[JsonIgnore]` で、通信に出さない（`ToJson`・`Clone` は元から `IgnoreReadOnlyProperties` で出していない）。列 DisplayName のプロパティは基底を `new` で隠し、列として運ぶ。
  - 大文字小文字だけ違うメンバー名の検査の名簿は、JSON に出る基底のメンバー（`RowState`）だけになる（`src/QuickER.CodeGen.CSharp/CLAUDE.md`「エンティティのメンバー名の大文字小文字」）。
- ガード：`CodegenCaseTests` の行 `exec-remote-json-wire-shape`・`exec-remote-json-wire-shape-value-objects`（生成した `RemoteJson.Options` で、2 つの列挙の全部の名前の往復・null 許容の列挙の null・断る 11 の形・列挙に無い値を書かない・エンティティの中の RowState を名前で書く、と、通信と `ToJson` に計算プロパティが無い・`ToJson` の RowState は数・`Clone` が RowState を保つ・列 display_name の往復）・`ConcurrencyRemoteInMemoryRuntimeTests.NonDeclaredEnumOverTheWire_IsRejectedWith400`（生の JSON で Mode と RowState を宣言どおりの名前でない形で送ると 400 で、更新が適用されない）・`compile-member-name-case-derived-flags`・`GeneratedMemberNameCaseTests`。

## OpenAPI の説明書

- 生成サーバーのエンドポイントは、ASP.NET Core の OpenAPI（`Microsoft.AspNetCore.OpenApi`）が説明書を作れるメタデータを常に持つ（B）。利用者が `AddOpenApi()`・`MapOpenApi()` を呼んだときだけ説明書が出る。生成コードは OpenAPI のパッケージを参照しない（ランタイムパッケージの依存集合は変えない）。
  - CRUD の 8 操作と名前付きクエリは `RemoteServerEngine.MapJsonOperation` の 1 か所で、タグ（ルート名）・要求の型（`Accepts`）・応答の型（`Produces` 200）・`RemoteError` の 400 / 500、更新・保存の 409、グラフ保存の説明を付ける。バイナリ転送は GET（200 octet-stream・400・404・500）・PUT（204・400・404・411・413・500・`Accepts` octet-stream）・DELETE（204・400・404・500）。
  - ハンドラは `Func<HttpContext, Task>`（バイナリは `(HttpContext, string? id)`）で渡す。`(HttpContext) => Task` のラムダは `RequestDelegate` の多重定義に結び付き、`MethodInfo` を持たないので説明書に載らない。
  - **生成のエンドポイントに `WithName`（エンドポイント名）を付けない。operationId は説明書の変換だけが付ける**。操作の名前は `RemoteOperationMetadata`（ルート名と操作名）で持つ。エンドポイント名はルーティングがアプリ全体で一意を求めるので、付けると、同じアプリに 2 回張る構成（プレフィックス違い）や同じ名前のエンティティを持つ 2 つの生成物を載せる構成で、最初の要求でマッチャーの構築が投げて、すべての要求が 500 になる。説明書の operationId はルーティングに効かない。ガード：`BinaryColumnRemoteAdoSqliteRuntimeTests` の 9c（同じ列の路を 2 つのグループに張る）・`RemoteServiceRuntimeTestsBase` のテスト 23（CRUD と名前付きクエリを同じアプリに 2 回張る。派生 `CrudParityRemoteAdoSqliteRuntimeTests`・`CrudParityRemoteEfCoreSqliteRuntimeTests`）。
  - 生存確認（`health`）と同期の 5 つのエンドポイントは `ExcludeFromDescription()` で説明書から外す（生成クライアントのための路で、契約でない）。
- `GenerateOpenApi`（HTTP サーバーの生成が要る。無ければ生成時エラー `CodeGen_Error_OpenApiRequiresRemoteServices`）は `{ベース名}.OpenApi.g.cs`（分割は `OpenApi.g.cs`・層はサーバー）に拡張メソッド `AddGeneratedRemoteOpenApi(this OpenApiOptions)` を出す（C）。テンプレートは `_11_OpenApi.scriban`、図から決まる表は `CSharpGenerationModelBuilder.OpenApi.cs`。
  - 変換は説明書を通信の形にそろえる：生成の型（表で判定し、同じアセンブリの利用者の型を巻き込まない）のプロパティ名と `required` を CLR 名へ・数の文字列の跡を消す・値オブジェクトを中身の型と生成器が知る制約（最大長・decimal の精度とスケールの範囲）へ・`RowState`・`ConcurrencyMode` を名前の列挙へ・生成の型のオブジェクトを `additionalProperties: false` に。操作 ID は `RemoteOperationMetadata` から `{ルート}_{操作}`。説明書の変換が生成の操作を見つけるのは、操作の変換が `OpenApiOperation.Metadata` に置く印（ルートと操作名）で、operationId を `_` で分けて読まない（数字で始まる表名のルートは `_` で始まり、ルート名が `_` を含みうる）。保存・挿入・更新の結果の `Values` はエンティティごとの列の形のコンポーネントへ、GetById・単一行のクエリの結果は null を許す形へ。
  - 変換なし（B だけ）の説明書のスキーマは通信と合わない（ASP.NET Core の既定の JSON の設定で書かれ、camelCase・値オブジェクトが `{value, displayValue}`・列挙が数になる）。operationId も持たない。docs にも書く。
  - 変換の operationId は `{タグ}_{操作}`（タグはルート名）。同じアプリに 2 回張ると説明書の中で operationId が重なるので、避けるならプレフィックスごとに別の説明書にする（`AddOpenApi("名前")` と文書の絞り込み。docs）。
  - 名前付きクエリの要求の本文のプロパティ名は、クライアントの匿名型・サーバーの要求の record・ハンドラの読み出しが `CSharpGenerationModelBuilder.PayloadPropertyName` の 1 か所から取る（PascalCase。説明書が宣言する CLR 名と一致する）。サーバーは大文字小文字を区別せずに読む。
  - 説明書に載せないもの：利用者が `OnValidate` に書いた規則。利用者が自分のエンドポイントで同じ生成の型を返すと、同じコンポーネントを共有するので通信の形で書かれる（docs の既知の限界）。
- **同じ `OpenApi.g.cs` が Microsoft.OpenApi 2.x（`Microsoft.AspNetCore.OpenApi` 10.0.x・net10.0）と 3.x（11.0.x・net11.0）の両方でコンパイルでき、どちらでも同じ意味の説明書を作る**。版ごとの生成コードは作らない。利用者は TFM と同じ主版の `Microsoft.AspNetCore.OpenApi` を参照し、Microsoft.OpenApi は明示しない（AspNetCore.OpenApi 10.0.x の依存は Microsoft.OpenApi [2.13.0, 3.0.0)・11.0.0 は [3.11.0, 4.0.0) なので、net10.0 で 3.x を明示すると依存の範囲の外になる）。
  - 3.x は本文の媒体型の値を読み取り専用のインターフェイス `IOpenApiMediaType` にする（参照の媒体型 `OpenApiMediaTypeReference` は参照先の共有のスキーマを返す）。媒体型の列挙は型推論のヘルパー（`ValuesOf`・`InlineMediaOf`）で書き、書き込む経路（数の文字列の跡を消す・200 の本文のスキーマを差し替える）はインラインの `OpenApiMediaType` だけを扱って参照の媒体型を書き換えない。2.x の型名・3.x だけの型名を書くと、片方の版でコンパイルできない。応答の参照（`OpenApiResponseReference`）を通した本文は、両方の版で書き換えの対象（`IOpenApiResponse` の `Content` を読む）。ASP.NET Core 10・11 は生成のエンドポイントの応答も媒体型も参照で出さない（10.0.15 と 11.0.0 で作った説明書に components の responses・mediaTypes は無い）。
  - ASP.NET Core 11 は NULL 許容のスカラーの結果を型の配列でなく `oneOf`（null と値）で書く。`DateTime` の format を外す枝は、根の format と、`oneOf` の null でない選択肢の format の両方を外す。説明は根に置く（`??=`。11 でも説明は根に残る）。
  - 外すと：.NET 11 へ上げた利用者のサーバーが `OpenApi.g.cs` のコンパイルエラーで止まる（媒体型で CS0019 が 3 件・CS0266 が 1 件）。3.x のホストで DateTime? の結果が `date-time` を持ち、Kind を運ばない通信と食い違う。
  - 根拠の範囲：3.x のコンパイルを見るのは、OpenAPI＋リモート・インライン・層別でないコンパイルの行だけ。網羅の配列（行列）・パッケージ参照モード・層別の行には掛けない（同じテンプレートの同じ固定のコードで、段は 1 アセンブリへまとめてコンパイルする）。
  - 確かめられない範囲（CI に .NET 11 のホストが無い）：3.x のホストが作る説明書の中身（承認テストが写すのは null と値の `oneOf` の形だけ）・`InlineMediaOf` の腕（2.x では何も絞らず、ASP.NET Core 11 は生成のエンドポイントの本文をインラインで書くので、参照の媒体型を作るホストは無い）・11.0.x の後のパッチと 3.x の後の minor（参照の組は 11.0.0 と 3.11.0 に固定）。
- ガード：`OpenApiDocumentDriftTests`（承認ファイル 2 本。`RemoteServiceFixture.openapi.json` は変換つきで通信の形まで固定する。`SyncFixture.openapi.json` は変換なしで、固定するのは路・操作・状態コードと、同期と生存確認の路が無いことだけ＝型の正しさは表明しない）・通信の照合 `OpenApiWireCheck`（`CrudParityRemoteAdoSqliteRuntimeTests`・`CrudParityRemoteEfCoreSqliteRuntimeTests` と実装先の一致の実装先 Remote が、生成クライアントの要求と応答を、同じプロセスのサーバーの説明書の路・状態コード・本文の種類・JSON Schema 2020-12 と照らす）・`CodegenCaseTests` の行 `compile-single-option-generate-openapi`・`diag-openapi-*`・`files-*-openapi*`・`exec-remote-json-wire-shape` と `exec-remote-json-wire-shape-value-objects`（生成物の説明書で、`DateTime` の列に format が無く `DateTimeOffset` の列は `date-time`。数字で始まる表 `3d_model` を含むすべての生成の操作が operationId を持ち、GetById の 200 が null を許し、挿入・更新・保存の 200 がエンティティごとの結果のコンポーネントを指す（チェック `openapi-every-operation-fixed`）。通信の照合のフィクスチャは値オブジェクトでない日時の列を持たないので、素の `DateTime` の枝はここで見る）。mutation 実証済み（変換の腕ごと・409 の宣言・クライアントの引数の名前・`WithName` を戻す・操作を印でなく operationId の `_` で見つける、の各回で赤。同期のエンドポイントの `ExcludeFromDescription` を外す腕は、同期のハンドラが `RequestDelegate` に結び付くラムダで元から説明書に載らないので赤にならない）。
  - 2.x・3.x の両対応のガード：`CodegenCaseTests` の行 `compile-single-option-generate-openapi`・`compile-query-include-remote-openapi` の段 `compile:openapi3`（生成物を net11.0 の参照パック・`Microsoft.AspNetCore.OpenApi` 11.0.0・Microsoft.OpenApi 3.11.0 でコンパイルし、エラーも警告も赤。判定役は `OpenApi3Compile`）・`CodegenCaseTests.OpenApiCompileRows_CarryOpenApi3Stage`（段を持つ行と、OpenAPI＋リモート・インライン・層別でないコンパイルの行がちょうど一致）・参照の組の自己検査（`OpenApi3ReferenceSet`。System.Runtime・AspNetCore.OpenApi が主版 11、Microsoft.OpenApi が主版 3 でなければ名指しの例外。版は `QuickER.Tests.csproj` のプロパティの 1 か所で、PackageDownload は lock ファイルに載らない）・`OpenApiDocumentDriftTests` の関係（NULL 許容の結果を `oneOf` で書くホストの形に書き換えても、null の選択肢を型の配列へ畳むと承認ファイルと同じ）。mutation 実証済み（3 か所の列挙と 200 の本文の取り方を 2.x の形へ戻すと段 `compile:openapi3` が赤・3.x だけの型名を書くと 2.x の段 `compile` が赤・版を 2.13.0 へ向けると自己検査が赤・行の段を外すと表の不変条件が赤・`oneOf` の選択肢の format を残すと承認テストが赤。`InlineMediaOf` の腕は上の確かめられない範囲）。
  - 通信の照合の JSON Schema の検証は JsonSchema.Net 8.0.5（MIT の最後の版）に固定する。9.0.0 から OSMF EULA になるので上げない（`Directory.Packages.props` のコメント）。

## 1 行だけの要求は列だけを運ぶ

- 生成クライアントの Insert・Update・CheckUniqueness・CheckReferences は、要求の本文を `RemoteJson.RowOnly`（`RemoteJson.Options` から作り、`[NavigationReference]` のプロパティを書かない設定）で書く。サーバーのこの 4 つの操作は行の列だけを読む。グラフ保存は子が保存の対象なので `RemoteJson.Options` のまま運ぶ（自分の下に自分を持つ行はその位置を外す。→ `src/QuickER.Runtime/CLAUDE.graph-save.md`「自分の下に自分を持つ行」）
  - 理由：`ReferenceHandler.IgnoreCycles` は、書いている途中の先祖をもう一度書く位置を `null` にする。自己参照の表で行が自分自身を子の一覧に持つと、一覧の要素が `null` になり、説明書のスキーマに合わない。`IncludeJsonIgnoreOnParentNavigation` を無効にして親参照が本文に載る構成でも、同じ設定が親参照を書かない
  - `RowOnly` は internal で、公開の面を増やさない（クライアントの固定部と同じアセンブリにある）。応答は `Options` のまま
- ガード：実装先の一致のシナリオ `self-reference-filled-*`（子の一覧に自分自身を入れた行を、挿入・更新・一意と参照の照会へ、コレクションの 3 つの形で渡す。実装先 Remote の通信の照合が要求の本文を説明書と照らす）。mutation 実証済み（挿入・更新・2 つの照会のそれぞれで `RowOnly` を外す）

## Include の応答は読んだ親だけを運ぶ

- 親参照のナビゲーションは `[JsonIgnore]` なので、`RemoteJson.Options` では運ばない。一緒に取るナビゲーションを持つ名前付きクエリの応答だけを、公開の設定 `RemoteJson.WithParentReferences`（`RemoteJson.Options` から作り、修飾子 `NavigationJson.IncludeNavigationProperties` を足したもの）で書き、生成クライアントも同じ設定で読む。汎用のエンドポイントと保存の要求は今のまま運ばない
  - 修飾子は `[NavigationReference]` の付いたプロパティだけを、`[JsonIgnore]` で無効になったものは消して作り直す（足りない Get / Set を補うだけでは書き出しに載らない）。SQL Server の FOR JSON の読み込みも同じ修飾子を使う（写しを置かない）
  - **null のナビゲーション（読んでいない親参照）は書かない**（`ShouldSerialize`）。書くと子の一覧の行が `"Order": null` を運び、「親が無い」と「読んでいない」が区別できず、説明書の子の行のスキーマ（`additionalProperties: false`）にも合わない。受け手は書かれていない親参照を null で読む。列の null は今までどおり書く
  - 独自の口も同じ部品で書く：サーバーは `RemoteServerEngine.ExecuteAsync(context, handler, resultOptions)`、クライアントは `InvokeAsync` / `InvokeNullableAsync` の `responseOptions`（要求は `RemoteJson.Options` のまま）
- 除外した無制限バイナリ列の取り除き（`StripExcludedFromResult`）は、カスケードの子に加えて読んだ親参照も歩く（訪問済みの集合つき）。EF Core のサーバーは親も全列で読むので、外すと Include のクエリでだけ blob が運ばれる
- 説明書の変換は、親参照を読むクエリの行を操作のコンポーネント `{ルート}_{操作}Row`（エンティティのスキーマの写しに、読んだ親参照ごとに親のコンポーネントか null を足したもの・`additionalProperties: false`）で説明し、一覧の要素か単一の本文を差し替える。親参照は `required` にしない（null を書かないため）。表は `IncludedParents`（`CSharpGenerationModelBuilder.OpenApi.cs`）
- ガード：`RemoteServiceRuntimeTestsBase.IncludeQueries_CarryParentReferencesOverHttp`（生の HTTP で GetAll・GetById に親が無く、Include のクエリにある・子の行は親参照を持たない・生成クライアントが読み戻す・通信の照合。派生 `CrudParityRemoteAdoSqliteRuntimeTests`・`CrudParityRemoteEfCoreSqliteRuntimeTests`）・`CodegenCaseTests` の行 `exec-remote-json-with-parent-references`・`exec-remote-json-with-parent-references-value-objects`（親参照を書いて読む・`Options` は書かず読まない・ほかの書き方は同じ・読んでいない親参照は書かない・循環で投げない）・実装先の一致のシナリオ `named-query-include-parent-list`・`named-query-include-single-parent-and-children`・`named-query-include-role-named-parents`（実装先 Remote の通信の照合）・`BinaryColumnRemoteEfCoreSqliteRuntimeTests.IncludedParent_DoesNotCarryExcludedColumns`・`OpenApiDocumentDriftTests`・`GeneratedRuntime/Parity`。mutation 実証済み（修飾子を `??=` の形へ戻す・null も書く・クライアントかサーバーの設定を外す・説明書の行のコンポーネントを作らない・取り除きの親の腕を外す、の各回で赤）

## 除外した無制限バイナリ列を値として運ばない

- blob はバイナリのエンドポイントだけで運ぶ。除外した無制限バイナリ列を、JSON の通信では値として運ばない。
- サーバーのエンジン（`RemoteServerEngine.ExecuteAsync`＝JSON のエンドポイントがすべて通る 1 か所）は次の 2 つを行う。
  - 処理の間、`UnboundedBinaryColumns.EnterRemoteRequest()` の印（Core・AsyncLocal）を立てる。同時に走る別の要求と呼び出し元には見えず、入れ子は破棄で外の状態へ戻る。
  - 処理が返したエンティティ（単体か列・`[NavigationReference]` のナビゲーションで一緒に読んだエンティティの全部）の除外列を `UnboundedBinaryColumns.StripExcludedFromResult` で未取得の値へ戻してから書く。射影の DTO・件数・応答の封筒はエンティティでないので触らない（除外列を参照する射影は値を運ぶ）。戻すのは返すエンティティそのもので、要求の中で後に保存が無く、リポジトリは変更の追跡が持たないエンティティを返すため（EF Core は読み取りの前に作り読み取りの後に破棄する DbContext、インメモリは複製）。
    - 歩きは子方向・親参照の区別なく全部のナビゲーションを辿る（参照の等値の訪問済みの集合で循環を止める）。カスケードの子だけを辿ると、グラフ保存の対象にしない印のナビゲーションで Include した子の除外列が値のまま届く。ガード：`CodegenCaseTests` の行 `code-navigation-excluded-from-graph-save`（exec `strip-walks-excluded-children`）。mutation 実証済み。
- EF Core のリポジトリは、印が立っている間だけ、SaveChanges の前に毎回 `KeepStoredUnboundedBinaries`（更新する行の除外列の元の値を今の値にして未変更にする）を通す。送られてくる除外列は未取得なので、全列を書くと保存済みの blob が NULL や空になるため。
  - 毎回通すのは、後勝ちのやり直しで保存先の値を元の値として取り込む（`OriginalValues.SetValues`）と元の値が blob に戻り、次の変更の検出が除外列を書き換えた列として扱うため。
  - 挿入は送られた値を書く。直結の EF Core は全列を読み書きする（印が無い）。
- ガード：実装先の一致のシナリオ `blob-excluded-columns-read-and-write-guard`・`blob-unset-update-from-new-entity-keeps-blobs`・`remote-crud-round-trip`（EF Core のサーバー〔RemoteEfCoreOnly〕）、`BinaryColumnRemoteEfCoreSqliteRuntimeTests`（BinaryFixture・SQLite の EF Core のサーバー）、`BinaryColumnRemoteEfCoreSqlServerRuntimeTests`（ConcurrencyFixture の gadgets.attachment・実 SQL Server で版の古い ForceOverwrite の単一の更新とグラフ保存）、`BinaryColumnRemoteRequestMarkRuntimeTests`（破棄・入れ子・例外・非同期のメソッドから呼び出し元へ戻らない・並行の流れに見えない）。mutation 実証済み。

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
- ガード：`BinaryColumnRemoteAdoSqliteRuntimeTests` の 9b（`Stream_Put_WithoutOptIn_IsRejectedByDefaultRequestSizeLimit`＝生成クライアントで 413 の `RemoteRepositoryException` だけを合格にする。テストのクライアントだけ待ち時間を 30 秒にして負荷に依らず決定的にし、プロセスで最初の 413 はサーバー側の JIT で閉じるのが遅れて競合が出にくいので、同じ 413 の経路を `Expect` 付きの素の PUT で先に 1 回通してから確かめる）、`BinaryColumnRemoteAdoSqliteLengthRuntimeTests`（`BinaryLengthMismatchCases` を実サーバーへ流して blob が変わらない・長さちょうどのシークできない Stream は読んだバイト数がちょうど・`WithExactLength` 単体の同期と非同期の両方・307 で送り直す本文が開始位置から読まれる）、`BinaryColumn{AdoSqlite,EfCoreSqlite,RemoteAdoSqlite}RuntimeTests`・`BinaryColumnInMemoryRuntimeTests`（リモートは HTTP 越しの往復/404 false/DELETE→NULL/空ボディ 0 バイト/送信前 length 例外/`allowUnboundedUploads: true` での 31MB 転送成功と既定での 413 拒否の対照。CI 常時実行）。mutation 実証済み。

## DI 登録

- 非 keyed・keyed の 2 系統 ×（ベースアドレス版／HttpClient ファクトリ版）の 4 本を用意する。keyed 版は方言別拡張の keyed 版と対で、「サーバー＝HTTP・ローカル＝SQLite」のハイブリッド構成を組むための部品。
- 共有 HttpClient（`OwnedHttpClient`）も同じキーで `AddKeyedSingleton` する。非 keyed 登録とも別キーとも衝突せず、コンテナ所有（破棄も従来どおり）を保つ。
- ガード：`CrudParityRemote{AdoSqlite,EfCoreSqlite}RuntimeTests`（Kestrel を 127.0.0.1 の空きポートで in-process 起動・CI 常時実行）、`RemoteTransportRemoteAdoSqliteKeyedRegistrationRuntimeTests`（Kestrel 2 台をキー別に登録して往復・非 keyed 解決との分離・同一キー後勝ち・コンテナ所有の破棄）。
