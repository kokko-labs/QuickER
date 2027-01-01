# QuickER.Runtime.AspNetCore の詳細：サーバーの構成とエラーの分類・切断

索引は `src/QuickER.Runtime.AspNetCore/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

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
  - per-entity の `Map{E}Endpoints` は `MapCrud<TEntity,TKey,TRepository>(group, ルート名)` を 1 回呼び、バイナリ列ごとに `MapBinaryColumn<TKey>(group, ルート, allowUnbounded, read/write デリゲート)` を呼ぶ。計算列は `MapReadOnlyBinaryColumn` で `GET` だけをマップする。
  - キー復元はハンドラのラムダ内に置く。不正な `?id=` の 400 分類・411 の判定位置・DELETE=`write(null)` の構造を変えないため。
  - 同期は `MapSyncEndpoints` 系で、エンジンでなく生成側 `GeneratedRemoteEndpoints` の private ジェネリックメソッド（スキーマ依存ファイル在住）。`SyncPage` は版なしテーブルへの張り分けを per-entity 側の呼び分けで維持する。
  - 名前付きクエリのエンドポイントだけが per-entity のまま。
  - `{E}CheckUniquenessRequest` record は、既存 `RemoteEntityRequest<TEntity>` と完全同型のため持たない（private record なので公開 API 非破壊・ワイヤ互換）。
  - `RequireSyncSources` は `(Type, string)[]` の表と固定 foreach で書く。素の `Type[]` にしないのは、例外メッセージの型名表記（`int` 等の C# キーワード形）をテストが固定しており、実行時導出だと `Int32` に化けるため。報告名は生成時に書き下ろす。
- DI 解決も per-entity 側は `RemoteServerEngine.Repository<T>(context)` 経由に統一する。

## 500 の詳細非公開とサーバーエラーのフック

- `OnServerError` の partial 契約はアセンブリを跨げないため、メタデータ経由で繋ぐ。
  - 生成側 `GeneratedRemoteEndpoints` が `RaiseServerError`（メソッドグループ。partial 未実装でも実在する）を `RemoteErrorDetailPolicy(exposeErrorDetails, RaiseServerError)` としてグループのメタデータに載せ、エンジンの `WriteServerErrorAsync` がそこから呼び出す。
  - エンドポイント不一致時は「隠す＋フックなし」の安全側既定にする。
- 500 の詳細非公開スイッチも同じメタデータに乗る。ハンドラの署名は変えず、同一プロセスの複数グループが独立する。
- 500 を書く分類の catch は共通ヘルパー `WriteServerErrorAsync(context, ex)`（ログ→フック→本文の 3 手順を 1 箇所へ）を呼ぶだけにする。500 のフックの例外は隔離して別の 1 件として記録し、本文は必ず書く。
- 400/409/422 はスイッチの影響を受けない。400/409/422 ではログも `OnServerError` も呼ばない（両者は 500 専用）。例外は、理由を伏せて返す保存の断り（422 の `SaveRefused`）で、警告のログだけを書く（→ `src/QuickER.Runtime.AspNetCore/CLAUDE.client.md`）。
- 応答書き込みは共通ヘルパー `WriteErrorAsync(context, statusCode, type, message, conflict?, correlationId?)` へ集約する。
- ガード：`RemoteTransportRemoteAdoSqliteErrorDetailRuntimeTests`（500 の非公開/透過・相関 ID のログ突き合わせ・400/409 の対照・旧ボディ退化・バイナリ経路）。

## DB を使えない失敗の 503

- サーバーの失敗のうち、DB を使えなかったものは 500 の代わりに 503 で答える。判定は `IsDatabaseUnavailable` の 1 か所（`WriteServerErrorAsync` が呼ぶ）で、サーバー自身のリポジトリが投げた `WriteOutcomeUnknownException` か、例外の連鎖に DB の例外（`DbException`）を含み `RemoteConnectivity.IsUnreachable` が真の失敗。
  - 503 も 500 と同じ 1 か所で書き、ログ・`OnServerError`・`exposeErrorDetails`・相関 ID の扱いは 500 と同じ。隠すときの固定文は `The database is unavailable.`。
  - DB の例外を含まない網の失敗（フックや手書きの partial が呼んだ HTTP）は 500 のまま。届かない判定だけで 503 にすると、サーバーの不具合が一時的な停止に見えて、クライアントが書き込みを結果不明として扱う。
  - 要求のタイムアウトは 504 のまま（「切断とタイムアウト」）。OpenAPI の説明書は全操作に 503 の `RemoteError` を載せる。
- クライアントは 503 を、ゲートウェイの 502・503・504 と同じく答えが来なかったものとして分類する（`RemoteFailures.Classify` の NoAnswer）。読み取りは `IsUnreachable` が真の `RemoteRepositoryException`、変更系の操作は `WriteOutcomeUnknownException`（`src/QuickER.Runtime.AspNetCore/CLAUDE.client.md`「届かない判定と結果不明の包み（クライアント）」）。
- ガード：`table:DatabaseConnectivity`（リモートの行＝サーバーの実装先 × 起こし方 × 操作で 503・包み・ログ・`OnServerError` を見る。起こし方 `ServerNetworkFailure` の行は 500 のまま）・`OpenApiDocumentDriftTests`（503 の宣言）。

## 400 の分類

- 境界は「`ReadRequestAsync` と `ParseKeyFromQuery` の 2 関数内の失敗」で、内部マーカー `RemoteBadRequestException` に包み直して `ClassifyFailuresAsync` が catch する（例外型の列挙をしない）。
- 分類の catch の並びは `ClassifyFailuresAsync` の 1 か所だけにする。`ExecuteAsync` と blob の 3 executor（Download / Upload / Delete）は、本体をこれへ渡すだけ。
- 必須フィールド欠落も 400 にする。
  - エンベロープは positional record のため `{}` は Entity / Entities / 参照型キーが既定の null のまま通り、リポジトリ奥の null 引数例外＝500＋ログ＋フックに化けるため。
  - 共有ヘルパー `Required<T>(T? value, string name)`（無制約ジェネリック＝値型キーは素通し）を、Insert / Update / Save / SaveMany の Entity・SaveMany の Entities・GetById / Delete の Id へ適用する。
  - per-entity のマップを組み立てるモデルビルダー側（`CSharpGenerationModelBuilder.Remote.cs`）も同じ規則で、重複事前チェック（CheckUniqueness）の entity と名前付きクエリの参照型パラメータ（VO・string・`IReadOnlyList<T>`）を包む。判定は `QueryPayloadParameter.IsReferenceType`（列由来は `IsUnderlyingReferenceType`、VO・トークン由来は `CSharpTypeInfo.IsReferenceType`）。
- リスト内 null 要素は 400 にしない。3 実装先の SaveAsync がいずれも `entity is not null` で除外しており、直結の契約どおり黙って無視するのが正。応答収集側（`CollectAllRows`）の null ガードで NRE→500 を塞ぐ。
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
   - 応答の開始前は、トークンが立っていれば知らせない（`ApplicationAbortedConnection` の Information ログを毎回出さない。連結トークンへ差し替えたミドルウェアが、自分の 504 を書ける）。
   - 応答の開始後は、トークンの状態に依らず必ず知らせる。`RequestAborted` を連結トークンへ差し替えるミドルウェアがあると、トークンが立っていてもホストは打ち切りを知らないので、知らせないと応答が正常に終わり、途中までのダウンロードがクライアントに完全なものと見える。
     ガード：`RemoteTransportRemoteAdoSqliteHostConfigurationRuntimeTests` の `CutDownload_*`・`CutErrorBody_*`（開始後）・`ReplacedTokenBeforeResponse_*`（開始前。ミドルウェアの 504 が届くことと、誰も状態コードを設定しない本文の無い 200 が、クライアントのどの操作でも成功と見えないこと）。mutation 実証済み（条件からどちらの枝を外しても赤）。
   - `ConnectionAbortedException` を含めるのは、MinRequestBodyDataRate 違反などで Kestrel 自身が接続を中断した要求も応答を届けられない点は同じだから。トークンが立つ前に届いても 500＋ログ＋フックにしない（誤った警報を出さない）。
   - 切断として扱った要求は Debug で 1 行だけ記録する（`LogClientDisconnect`）。
3. 分類した応答の書き込みは catch の外で 1 回だけ行い、切断で失敗したら黙って終える（書いている最中にトークンが立つと `WriteAsJsonAsync` が `OperationCanceledException` を投げる）。`ReadRequestAsync` も切断（同じ判定）なら `RemoteBadRequestException` に包まない。

- 既知の残余：`ConnectionResetException` を使わないホスト（HTTP.sys 等）では、トークンより先に別の `IOException` が届くと 400 / 500 になり得る（Kestrel と IIS は `ConnectionResetException`）。HTTP/2 のストリームのリセットは型を持たない `IOException`（InnerException なし）で来るので、HTTP/2 では時期への依存が残る。見送りで、docs の既知の限界に書く。
- ガード：`RemoteTransportRemoteServerEngineRuntimeTests` の `Json_` / `Upload_ClientDisconnectsMidBody_IsNotAnsweredAsFault`（生ソケットで FIN / RST × JSON / アップロード × トークンの時期。要求の寿命の機能を差し替えて「分類まで立たない」〔Late〕「分類の前に立ちホストも知っている」〔Early〕を決め、実 Kestrel のままの 2 通りを持つ。全ケースで回線 0 バイト・Error のログ 0・OnServerError のフック 0 を厳密に表明する）。`RemoteTransportRemoteAdoSqliteHostConfigurationRuntimeTests` の HTTP/2 のケースは、トークンが立っている間の緑を固定するだけで、決定的な赤は作らない。

### 要求のタイムアウト

- ホストの要求のタイムアウトは切断と取り違えない。`ClassifyFailuresAsync` は、切断の catch より前で `IHttpRequestTimeoutFeature.RequestTimeoutToken`（`RequestTimeouts` が置く。要求のトークンより先に立つ）を見て、時間切れなら失敗を `OperationCanceledException` としてミドルウェアへ返す（取り消し以外の型は内側に包む）。ミドルウェアが 504 で答える。
  - 切断として飲み込むと、JSON は空の 200、アップロードは応答なしで終わる。判定を要求のトークンで行うと、本文の読み取りの例外が先に来る形で時期に依存する。
  - ほかのミドルウェアの連結トークンは見分けられない（docs の既知の限界）。開始前はミドルウェアが答え、開始後は接続を中断する（上の「本文の途中の切断」）。
  - アップロードの時間切れで Kestrel が本文の読み捨ての失敗を Error で 1 件記録するのはエンジンの外の後始末で、504 は届く。`context.Abort()` で消すと 504 が届かなくなるので採らない。
- 要求のトークンが立った後の DB の例外（`System.Data.Common.DbException`）も切断に数える。SqlClient は取り消しを `SqlException` で報告するため。それ以外の型は、クライアントがいなくなっていても 500＋ログ＋フックのままにする（遅い経路の本物の不具合を隠さない）。
- アップロードの本文は前進専用の包み（`ForwardOnlyRequestBody`）で渡す。`EnableBuffering` のホストでは本文がシーク可能になり、バッファした分だけの長さが宣言長と食い違ってすべて 500 になるため。
- バイナリの PUT は `?id=` のキーを 411 / 413 の検査より先に読む。
- ガード：`RemoteTransportRemoteAdoSqliteHostConfigurationRuntimeTests`（RequestTimeouts の止まった PUT・遅い Save の 504・EnableBuffering 3 通り・投げるフック・キーの 2 件・HTTP/2）、`RemoteTransportRemoteAdoSqlServerRuntimeTests`（実 SQL Server でクエリ中の取り消し＝Debug 1 件だけ。対照＝取り消しと重なった DB でない失敗、取り消していない DB のエラーは Error＋フック）、`RemoteTransportRemoteServerEngineRuntimeTests` の「サーバーのタイムアウトは、要求のトークンが立っていなくても…」、`BinaryColumnRemoteAdoSqliteRuntimeTests` の 9c（上限超え＋読めないキーは 400）。

## DI 登録

- 非 keyed・keyed の 2 系統 ×（ベースアドレス版／HttpClient ファクトリ版）の 4 本を用意する。keyed 版は方言別拡張の keyed 版と対で、「サーバー＝HTTP・ローカル＝SQLite」のハイブリッド構成を組むための部品。
- 共有 HttpClient（`OwnedHttpClient`）も同じキーで `AddKeyedSingleton` する。非 keyed 登録とも別キーとも衝突せず、コンテナ所有（破棄も従来どおり）を保つ。
- ガード：`CrudParityRemote{AdoSqlite,EfCoreSqlite}RuntimeTests`（Kestrel を 127.0.0.1 の空きポートで in-process 起動・CI 常時実行）、`RemoteTransportRemoteAdoSqliteKeyedRegistrationRuntimeTests`（Kestrel 2 台をキー別に登録して往復・非 keyed 解決との分離・同一キー後勝ち・コンテナ所有の破棄）。
