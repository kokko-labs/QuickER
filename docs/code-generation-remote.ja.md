# リモート

*[English](code-generation-remote.md) | 日本語*

このページは[生成コードの使い方](code-generation.ja.md)の一部で、次の節を扱います。

- [リモート対応インターフェイス（`--generate-remote-contracts`）](#リモート対応インターフェイス--generate-remote-contracts)
- [リモートサービス（`--generate-remote-services`）](#リモートサービス--generate-remote-services)

## リモート対応インターフェイス（--generate-remote-contracts）

`I{Entity}Repository` は、CRUD・保存・名前付きクエリに加え、`Query()`（式木クエリ）・生 SQL・一括追加まで全メソッドを持つ全機能面です。
`--generate-remote-contracts`（quicker.json の `GenerateRemoteContracts`、GUI「リモート対応」行の「リモート操作用の Repository インターフェイスを生成する」チェックボックス）を指定すると、リモート操作用のインターフェイスを追加生成します。

| 面 | インターフェイス | 含まれる操作 |
|---|---|---|
| リモート面（追加生成） | `I{Entity}RemoteRepository` | CRUD（GetById / GetAll / Insert / Update / Delete）・グラフ保存（Save）・名前付きクエリ |
| 全機能面 | `I{Entity}Repository`（リモート面を継承） | 上記＋ `Query()`（式木）・生 SQL 3 種・一括追加 |

リモート面の全メソッドは、引数・戻り値が純粋なデータ（エンティティ・主キー・件数）だけで構成され、原理的にネットワーク境界を越えられます。
アプリ本体をリモート面だけに依存させておけば、将来 Repository の実体を Web サービス経由のリモート実装へ差し替えるときも、境界を越えられない操作を使っていればコンパイルエラーで気づけます。
式木や生 SQL が必要な処理は `I{Entity}Repository` を使えばよく、「ここは DB 直結が必要」なことが型で読み取れます。

```csharp
// アプリ本体はリモート面だけに依存する（将来リモート実装へ差し替え可能な部分）
public sealed class OrderService(IOrderRemoteRepository orders)
{
    public Task<IReadOnlyList<OrderEntity>> GetByCustomerAsync(int customerId, CancellationToken ct) =>
        orders.GetByCustomerAsync(customerId, ct);   // 名前付きクエリはリモート面に載る
}

// 生 SQL・式木クエリが要る処理は全機能面を要求する（DB 直結前提であることが型で明示される）
public sealed class OrderMaintenance(IOrderRepository orders)
{
    public Task<int> ArchiveAsync(CancellationToken ct) =>
        orders.ExecuteSqlAsync("UPDATE orders SET archived = 1 WHERE ...", cancellationToken: ct);
}
```

このオプションは純粋に追加的です。
ON にしても `I{Entity}Repository`・実装クラス・DI の実装登録は変わらず、リモート面が同一インスタンスへの転送として DI に追加登録されるだけなので、既存コードを壊さずいつでも有効化できます（`AddGenerated*Repositories` でどちらの面も解決できます）。

## リモートサービス（--generate-remote-services）

`--generate-remote-services` を指定すると、リモート面を HTTP + JSON でネットワーク越しに提供するクライアントとサーバー実装を生成します（quicker.json の `GenerateRemoteServices`、GUI「リモート対応」行の「HTTP クライアント / サーバー実装を生成する」チェックボックス）。
リモート面 `--generate-remote-contracts` は自動的に有効になります。

| 生成物 | 置き場所 | 内容 |
|---|---|---|
| HTTP クライアント実装 | 本体生成物へ同梱（依存は BCL の `HttpClient` のみ） | `Http{Entity}RemoteRepository`（`I{Entity}RemoteRepository` 実装）＋ `AddGeneratedHttpRemoteRepositories` |
| サーバー実装 | `{ベース名}.RemoteServer.g.cs`（別ファイル） | `MapGeneratedRemoteEndpoints`（Minimal API。`POST {prefix}/{エンティティ}/{操作}`・prefix 既定 `/quicker`） |

推奨のプロジェクト構成は共有クラスライブラリ（本体生成物、つまりエンティティ・契約・クライアント実装）を、サーバー（ASP.NET Core）とクライアントアプリ（WPF 等）の両方が参照する形です。
サーバーファイルだけを、サーバープロジェクトへ置きます。

```csharp
// ---- サーバー（ASP.NET Core・Microsoft.NET.Sdk.Web）----
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddGeneratedSqliteRepositories(connectionString);   // 実体は QuickER 版 Repository でも EF Core 版 Repository でもよい

var app = builder.Build();
// 認可の要否は既定値を持たない必須引数 RemoteAccess で明示する（詳細は「注意」節）。
// 500 応答はサーバー側の詳細を既定で隠す。IsDevelopment() を渡せば開発時だけ実メッセージ・本番は汎用文言になる
app.MapGeneratedRemoteEndpoints(
    RemoteAccess.RequireAuthorization,
    exposeErrorDetails: app.Environment.IsDevelopment()
);
app.Run();

// ---- クライアントアプリ（DI 登録 1 行で直結⇔リモートを切り替え）----
// 直結:    services.AddGeneratedSqliteRepositories(connectionString);
// リモート: services.AddGeneratedHttpRemoteRepositories("https://server:5001/quicker");
// アプリ本体はどちらでも IOrderRemoteRepository を注入して使う（コード変更なし）
```

動く実例はリポジトリの [samples/ec-order-remote](../samples/ec-order-remote/README.ja.md) にあります（この推奨構成そのままの 3 プロジェクトを、実 2 プロセスで動かすサンプルです。名前付きクエリのリモート転送と `SaveConflictException` の型復元も実演します）。

### 認可とネットワーク境界

**生成されるエンドポイントは信頼できるネットワークの内側で使うことを前提にしています。**
認可が掛かる粒度はグループ全体だけで、行単位・テナント単位の絞り込みは生成コードのどこにもありません。
`RemoteAccess` を通過した呼び出し側は、Repository が生成された全テーブル（図の単一主キーの全テーブル）の全行を読み書き削除できます。
「このテナントの行だけ」「このユーザーが所有する行だけ」へ狭めるのは利用者側の責務で、戻り値の `RouteGroupBuilder` へ重ねるポリシーとして、あるいは生成エンドポイントの手前に置く自前のエンドポイントとして書いてください。

その際に併せて見積もるべき増幅が `Save` です。
`RowState.Removed` を持つルートのグラフは、`CascadeDelete`（既定で有効）のとき、一緒に読み込まれた子孫をその子孫自身の状態に依らず削除します。
1 リクエストが運べるノード数に、生成コードは上限を設けていません。
つまり 1 回のリクエストで、マスタ配下を丸ごと空にできます。
公開 API ではなく認証の内側に置く社内向けサービスとして扱ってください。

認証・TLS はスコープ外です。
認可を要求するかどうかは、既定値を持たない必須引数 `RemoteAccess` として呼び出し側が明示します。
ワイヤ形式は主キーを含む全列を受け付け、呼び出し側が名指しできる任意の行を読み書き削除できるため、この面を認可で守るかどうかを、誰も書いていない既定値が（開放側にも安全側にも）気づかないうちに決めることはしません。

- `RemoteAccess.RequireAuthorization` は、ASP.NET Core の既定認可ポリシーをグループ全体（health を含む）へ適用します。
  生成コードにできるのは認可の**要求**までで**用意**はできないため、ホスト側で認証・認可を構成していなければ全リクエストが失敗します。
- `RemoteAccess.AllowAnonymous` は「このマップ自体は何も要求しない」という宣言で、メタデータを一切付けません（`[AllowAnonymous]` を付けて、ホストの FallbackPolicy＝全エンドポイント既定認証必須の網から、生成面だけを抜くことはしません）。
  ローカル開発や、認可を別レイヤで掛ける構成で使ってください。
- 未定義値はマップ時に `ArgumentOutOfRangeException` で fail-fast します。

クライアント側は `AddGeneratedHttpRemoteRepositories(Func<IServiceProvider, HttpClient>)` で認証ハンドラ付きの HttpClient を構成してください。

**認可がエンドポイントを選ばずグループ全体へ掛かるのは意図的です。**
`Save` は `Delete` と同じ強さを持つからです。
`RowState.Removed` を含むグラフを送れば該当行は削除されるため、`Delete` だけを守って `Save` を開けておく方針は何も守っていません。
追加のポリシーは戻り値の `RouteGroupBuilder` へ重ねられます。

### 転送されるもの

直列化はエンティティの JSON 往復（`ToJson` / `Clone`）と同じ意味論です（VO は内包値・RowState 込み・親参照ナビは循環しない）。
クライアントとサーバーが共有の `RemoteJson.Options` を使います。
1 行だけを扱う要求（`InsertAsync`・`UpdateAsync`・`CheckUniquenessAsync`・`CheckReferencesAsync`）は行の列だけを運び、`SaveAsync` は子も一緒に送ります。

**列挙は宣言どおりの名前だけで運びます。**
通信を渡る列挙は `RowState` と `ConcurrencyMode` で、`"Added"` や `"Optimistic"` のように書きます。
読むのは宣言どおりの名前だけで、数・大文字小文字の違う名前・前後に空白のある名前・カンマ区切りの組み合わせは HTTP 400 になります。

**PostgreSQL の `cidr` と `inet` の値は文字列で運びます。**
`"10.0.0.0/8"` や `"10.0.0.1"` のように書き、縮めたアドレス（`"10.1"`）と、ネットワークの外のビットが立った `cidr`（`"10.0.0.1/8"`）は HTTP 400 になります。
`ToJson` と `Clone` は数で書きます。
エンティティの計算で出すだけのメンバー（`IsAdded`・`IsUpdated`・`IsRemoved`・`HasChanges`・`DisplayName`）は通信に出ません。
親参照ナビは `[JsonIgnore]` を持つので、リポジトリが読んだグラフは循環しません。
自己参照の表の行は、それでも自分の下に自分を持てます（[グラフ保存](code-generation-saving.ja.md#グラフ保存親子まとめて-1-回で保存)を参照）。
`SaveAsync` は、その位置を外して送ります。
ほかの循環が生じたとき（`IncludeJsonIgnoreOnParentNavigation` を無効にした場合や、ループを閉じるナビゲーションを自分で足した場合）は、`RemoteJson.Options` の `ReferenceHandler.IgnoreCycles` が、例外を投げる代わりに循環が閉じる位置へ `null` を書きます。
転送は成功し、受け取った側ではそのナビゲーションが気づかないうちに欠けた状態になります。

**`DateTime` は Kind を落として運びます。**
`RemoteJson.Options` は `DateTime` を時差も `Z` も付けない往復書式で書き、tick を保って `DateTimeKind.Unspecified` で読みます（`DateTime?` と値オブジェクトの中の `DateTime` も同じです）。
DB の実装先が `DateTime` を読み戻すときと同じ形なので、クライアントとサーバーの時差が違っても同じ時刻を送って保存し、暦の両端の `Local` の値も運べます。
`DateTimeOffset` は時差ごと運びます。

名前付きクエリは実装方式（簡易 DSL／生 SQL／手動実装）に依らず全部リモート面経由で呼び出せます（実装の実体はサーバー側のリポジトリです）。
名前付きクエリの引数は、パラメータ名の先頭を大文字にした名前をプロパティに持つオブジェクトで運びます（例：`{"CustomerId":1,"Take":20,"Skip":0}`）。
サーバーは名前を大文字小文字を区別せずに読みます。
ナビゲーションを読む名前付きクエリの応答は、読んだ親参照も `RemoteJson.WithParentReferences` で書いて運びます。
null の親参照は書きません（[名前付きクエリで一緒に読むナビゲーション](code-generation-queries.ja.md#名前付きクエリで一緒に読むナビゲーション)）。

グラフ保存（Save）成功後はローカルの `RowState` も確定します（直結時と同じ挙動です）。

楽観排他も転送されます。
`ConcurrencyMode` 引数は Update / Save のリクエストに含まれ、Insert / Update / Save の応答は、保存で採番された版を次の列の値の中に含めて運び、クライアントが手元のグラフへ書き戻します。
これによりリモートでも直結と同じ版を保持でき、再取得なしで同じエンティティを続けて保存できます。

**サーバーが入れた値も戻ります。**
Insert / Update / Save の応答は、保存の後にサーバーのエンティティが持つ列の値も運び、クライアントが手元のエンティティへ書き戻します。
サーバー側の Save フックが入れた値（監査列・フックが決めたキーなど）と、サーバーのリポジトリが保存の後に書き戻した値（EF Core のリポジトリが読み戻す、DB が作った値など）が戻ります。
Save の応答は、送った行ごとに、保存がその行にしたこと・保存の後の `RowState`・列の値を 1 つの一覧（`Rows`）で運びます。
一覧はキーでなく送ったグラフの中の位置（全部の行をカスケードの順にたどった順）で行と突き合わせるので、フックが決めたキーも正しい行へ戻ります。
サーバーは保存の前に行を数えておくので、保存がコレクションを変えても（削除した子を外す・EF Core が子を親のコレクションへ入れる）位置はずれません。
フックが飛ばした行と、削除の印を付けて送った行にも値を戻すので、サーバー側の Before がその行に書いた値も、直結と同じくクライアントへ届きます。
サーバー側のフックが削除の印を外したために残った行と、その下で保存が書いた行にも、版を含めて値を戻します。
保存が届かなかった行と、変更が無いまま親と一緒に消えた行の値は運ばないので、大きいグラフの削除でも応答は膨らみません。
応答は、サーバーのフックが飛ばした操作も、その行にフックが渡した理由つきで載せるので、クライアントの `SaveResult.Skipped` はクライアント自身のエンティティを名指します。
サーバーのフックが足した行の飛ばした操作は、送ったグラフに位置が無いので、件数だけを運びます（`SaveResult.UnsentSkippedCount`）。
サーバーが断った保存は応答でなくエラーを返すので、断られる前にサーバー側のフックが書いた値はクライアントへ届きません（直結ではエンティティに残ります）。
`RowState` も届くので、サーバー側のフックが変えるか削除の印を付けて、その保存では書かれなかった行は、直結と同じく、クライアントでも次の保存を待ちます。
保存が削除した行は `SaveResult.Deleted` が並べ、直結と同じ決まりで、保存で残った親のコレクションから外れます。
応答を待つ間に別の状態へ変えた行だけは、削除されていてもコレクションに残ります。
サーバー側のフックがコレクションに加えた変更（足した行・外した行）も応答は運ばないので、クライアントのグラフには現れません。
グラフの 2 か所にある 1 つのインスタンスは、サーバーへは 2 つの行として届き、フックがどちらに加えた変更もクライアントのインスタンスに入ります。
その行自身に変更が無ければ、保存が書くのは先の 1 つだけです。フックが後の 1 つに付けた状態はクライアントのインスタンスに入り、次の保存で書かれます。
保存の要求は親への参照を運ばないので、サーバー側のフックが子の行から親への参照をたどると、値は null です。
応答を待つ間にエンティティを変えても、その変更は残ります。
待つ間に値を変えた列は書き戻さず、その行を `Updated` のまま次の保存に回し、待つ間に足した行と削除の印も次の保存に回します。
送った行の主キーを待つ間に変えたときと、削除した行の印を待つ間に外して更新にしたときは、保存先にその行が無いので、次の保存は `NotFound` の `SaveConflictException` を投げます。
除外した無制限バイナリ列は運ばないので、クライアントの更新のガードはそのまま効きます。
クライアントは行の一覧を持たない応答と、一覧の数が送った行の数と合わない応答を `InvalidOperationException` で断ります（別の版の QuickER で生成したサーバーの応答）。
そのときサーバーでは保存がコミット済みなので、サーバーとクライアントは同じ版の QuickER で生成します。
Save の応答は保存した全行の全列を運ぶので、行の多い SaveMany では応答がおおむね要求と同じ大きさになります。

### エラーの分類

応答ごとの扱いをまとめると、次のとおりです（詳しくは続く段落）。

| 応答 | いつ | クライアントでの結果 |
|---|---|---|
| 400 | リクエストを解釈できない（不正な JSON・必須フィールドの欠落・未定義の `ConcurrencyMode`・ページング引数・バイナリエンドポイントの `?id=`・更新に載せた除外バイナリ列の値など） | `StatusCode` が 400 の `RemoteRepositoryException`。メッセージはリクエスト読み取りの失敗内容そのもの。サーバー側のログ出力も `OnServerError` も実行されない |
| 404 | バイナリエンドポイントで行が無い・NULL（`Type` が `"NotFound"` の `RemoteError` 本文つき） | `false` |
| 本文なしの 404 | ベースアドレスやプレフィックスの誤り、消えたルート、プロキシ自身の応答 | `RemoteRepositoryException` |
| 409 | サーバーの `SaveConflictException` | `SaveConflictException`（`Reason` / `EntityType` / `Key` つき） |
| 422 | `RequireAllOperations` を有効にした保存の操作を Save フックが断った | `SaveOperationRejectedException`（`Rejected` は、送ったグラフの中の行の位置からクライアント自身のエンティティを名指す。`HookTypeName` は `null`）。サーバー側のフックが足した行なら `Rejected` は `null`。サーバーはログに書かず、`OnServerError` も呼ばない |
| 422 | 保存がグラフを断った（`Type` が `"SaveRefused"` の `RemoteError` 本文つき） | `SaveRefusedException`（`Rows` は、文に出る行を、クライアント自身のエンティティで名指す）。サーバー側のフックが足した行が文に出るときと、断りがどの行も名指さないときは、決まった文だけが届いて `Rows` は空になり、サーバーは理由を警告としてログに書く。`OnServerError` は呼ばない |
| 411 | バイナリ PUT に `Content-Length` が無い（chunked） | 生成クライアントは常に `Content-Length` を付けて送るので起きない |
| 413 | バイナリ PUT の宣言長が実効上限を超える、またはサーバー基盤がボディのサイズ上限超過で拒否した（`BadHttpRequestException`） | 413 の `RemoteRepositoryException`（バイナリ PUT は本文を送る前に） |
| 500 | その他のサーバー例外 | `RemoteRepositoryException`。既定のメッセージは固定文言と `CorrelationId`（`exposeErrorDetails: true` ならメッセージを透過）。サーバー側はログに記録し `OnServerError` を実行する |
| 503 | サーバーが DB を使えなかった（DB へ届かない・DB の答えが無い・書き込みが行われたか分からない） | 読み取りは状態コード 503 の `RemoteRepositoryException`、書き込みは `WriteOutcomeUnknownException`。本文は 500 と同じ形で、固定文言は `The database is unavailable.`。サーバー側はログに記録し `OnServerError` を実行する |
| タイムアウトの状態コード（既定は 504） | ホストの要求のタイムアウト（`RequestTimeouts`）で打ち切られた | その状態コードの `RemoteRepositoryException` |
| 応答なし | クライアントがいなくなった要求 | （クライアントはもういない）サーバー側は Debug で 1 行だけ記録し、Error のログにも `OnServerError` にも出さない |
| 成功ステータスで本文が期待した JSON でない | プロキシやポータルの 200 ページなど。結果が null になり得ない操作の `null` 本文も含む | `RemoteRepositoryException` |

**例外は型が復元されます。**
サーバーの `SaveConflictException` は HTTP 409 を介して、クライアントでも `SaveConflictException` として送出されます（直結時と同じ catch が機能します）。
その他のサーバー例外は `RemoteRepositoryException` になります（ステータスコードは保持。メッセージの扱いは後述）。

同じ分類になるものがほかに 2 つあります。

- **成功ステータスなのに本文が期待した JSON でない応答。**
  応答しているのは生成エンドポイントではない別物（プロキシやポータルの 200 ページ）であることがほとんどで、実体は転送の失敗だからです。
  素の `JsonException` が出ると、他のリモート失敗と同じ catch で拾えません。
- **本文が JSON リテラル `null` の成功応答**のうち、結果が null になり得ない操作（`GetAll`・保存系・一覧/件数クエリ）のもの。
  `null` は正当な JSON なので、検査しないと素通りして、呼び出しから離れた場所の不明瞭な `NullReferenceException` になります。
  null が正当な結果である操作（`GetById`・単一戻り形・null 許容スカラーのクエリ）の 200 と `null` は、「該当行なし」です。

**リクエストを解釈できない場合は、500 ではなく 400 になります。**
リクエスト自体の読み取り中に失敗するものは、クライアントが送った内容の問題なので、HTTP 400 と `RemoteError`（`Type` は `"BadRequest"`）を返します（クライアントは `StatusCode` が 400 の `RemoteRepositoryException` を送出します）。
対象は次のものです。

- 不正な JSON・空ボディ・Content-Type の見出しの無い本文・型不一致
- 値オブジェクトの検証違反
- 必須フィールドの欠落（`Insert` / `Update` / `Save` / `SaveMany` への `{}`、参照型キーを省いた `GetById` / `Delete`）
- 宣言どおりの名前で書いていない列挙（`ConcurrencyMode`・エンティティの `RowState`）
- 名前付きクエリのページング引数がクエリパイプラインの受け付けない値（`take` が 0 以下・`skip` が負）
- バイナリエンドポイントの `?id=` 欠落や復元不能
- [除外したバイナリ列](code-generation-columns.ja.md#無制限バイナリ列の除外excludeunboundedbinarycolumns)に値を載せた更新（`Update` / `Save` / `SaveMany`）

最後のものは、リポジトリと Save フックを呼ぶ前に断り、メッセージが列を名指しします。
値は、その列の[バイナリ転送エンドポイント](#バイナリ転送エンドポイント無制限バイナリ列の-stream-アクセサ)で書いてください。

JSON でない Content-Type で送った本文は、リクエストの読み取りまで届きません。
どのエンドポイントも `application/json` を受け付けると宣言している（同じ宣言が OpenAPI の説明書の `requestBody` になります）ので、ルーティングが 415 Unsupported Media Type と空の本文で断ります。

400 ではサーバー側のログ出力も `OnServerError` フックも実行されません（どちらも 500 と 503 専用です）。
**メッセージは 500 のように伏せられません。
`exposeErrorDetails` が効くのは 500 と 503 だけです。**
載るのはリクエスト読み取りが失敗した内容そのもので、本文が不正なら直列化器の文言（読み取りを諦めた JSON パス・バイト位置。型不一致の失敗では、さらに変換先の .NET 型の名前）、値オブジェクトの検証違反ならその検証メッセージがそのまま入ります。
いずれもサーバーの状態ではなくクライアント自身のペイロードについての説明ですが、内部の名前は載ります。
この面を信頼できるネットワークの内側に置く理由が、ここにもあります。
サーバー基盤が拒否したリクエスト（`BadHttpRequestException`。例: リクエストボディのサイズ上限超過）は、その例外が持つステータスコード（413 など）をそのまま返します。

ただし、**ページングの 400 を生成クライアントが出すことはありません**。
同じ値を送信前に弾き、直結実装と同じ `ArgumentOutOfRangeException`（`SqlQuery.Skip` / `Take`・パラメータ名は `count`）を投げるためです。
実装を直結とリモートで差し替えても、呼び出し側が catch する例外型は変わりません。
サーバー側の 400 は手書きクライアント向けの防御として残っています。
除外したバイナリ列の値も同じで、生成クライアントは送信前に、直結実装と同じ `InvalidOperationException` を投げます。
なおページングの拒否は実装方式に依らず、ページング付きの名前付きクエリすべてに効きます。
生 SQL や手動実装なら `take: 0` を「0 件」として正当に扱う設計もあり得ますが、リモート面は一律 400（直結は一律 `ArgumentOutOfRangeException`）です。

**400 が守備範囲とするのは「リクエストの形」であって「エンティティの中身」ではありません。**
正常にデシリアライズできたエンティティ本文の内容は、入口で検証しません（例外は、上の除外したバイナリ列だけです）。
`{"Entity":{}}` のようなペイロードはエンベロープ検証（`Entity` フィールドの存在）を通過し、非 NULL プロパティが未設定のままリポジトリへ届いて、DB の制約違反、つまり 500 になります。
これは「サーバーが DB に聞くまで分からない内容不備」（存在しない親を参照する外部キー・UNIQUE 制約の衝突・桁あふれ）と同じクラスで、この線引きは意図的です。
必須プロパティの欠落だけを 400 に分類するとこのクラスの分類が割れ、入口で内容を検証すると、DB の規則をサーバー側へ複製することになります（未設定が正当な列、つまり除外バイナリ列や rowversion の免除も含めて）。
生成クライアントは常に全プロパティを直列化するため、このようなペイロードを作れるのは、そもそも手書きの呼び出し側だけです。

**500 応答はサーバー側の詳細を既定で公開しません。**
本文には固定文言（`An unexpected error occurred on the server.`）と `CorrelationId` が載り、クライアントでは `RemoteRepositoryException.CorrelationId` として取り出せます。
スタックトレースを含む例外全体は、常にサーバー側へ記録されます（`ILoggerFactory` 経由・カテゴリ `QuickER.RemoteServer`。ロギング未構成のホストでは何もしません）。
そのログ行にも同じ相関 ID が載るので、利用者から報告された ID を突き合わせれば、内部メッセージ（テーブル名・列名・接続文字列・ファイルパス）を信頼境界の外へ出さないまま、完全な記録に辿り着けます。

メッセージを透過させたい場合は、`MapGeneratedRemoteEndpoints(exposeErrorDetails: true)` を渡してください（このとき `CorrelationId` は null です）。
定型は `exposeErrorDetails: app.Environment.IsDevelopment()` です。
これを生成時オプションでなく実行時引数にしているのは、同じ生成物のまま開発と本番を使い分けられるようにするためです。
スイッチが変えるのは、クライアントから見える 500 と 503 の内容だけです。
サーバー側のログ出力と `OnServerError` フックはどちらのモードでも例外そのものを受け取ります。
また 400（上記のとおりリクエスト読み取りの失敗内容がそのまま載ります）と 409 の競合内訳（`Reason` / `EntityType` / `Key`。再取得リトライを組むための材料です）は自前の文言なので、スイッチの影響を受けません。
バイナリ転送エンドポイントの 500 も同じスイッチに従います。

### 届かないサーバーと結果の分からない書き込み

**`RemoteConnectivity.IsUnreachable(exception)` は、失敗した呼び出しが答えを得られなかったかを答えます。**
何も送られなかったとき（接続を断られた・名前を解決できなかった・接続の試みが時間切れになった）と、答えが届かなかったとき（接続がリセットされた・切れた、応答が HTTP でなかった、`HttpClient` のタイムアウトが切れた、ゲートウェイが 502・503・504 を返した、2xx の本文がエンドポイントの答えでなかった）に `true` を返します。
呼び出し元自身の取り消し、サーバーが返したどの状態コード（400・404・409・422・500）、制約違反のような DB が返したエラー、`WriteOutcomeUnknownException` には `false` を返します。
直結のリポジトリの失敗も同じ規則で読みます：開けなかった・切れた DB の接続と、コマンドのタイムアウトは届かないとみなします。
`AggregateException` は、中の例外がどれも届かないときだけ届かないとみなします。
DB の規則は SqlClient・Npgsql・MySql.Data・MySqlConnector・ODP.NET で確かめています。
ほかのドライバも同じ規則を通りますが、約束はしません。

デスクトップアプリは、サーバーに届かないときにローカルの DB へ切り替えるのに使えます。

```csharp
try
{
    orders = await remoteOrders.GetAllAsync();
}
catch (Exception ex) when (RemoteConnectivity.IsUnreachable(ex))
{
    orders = await localOrders.GetAllAsync();
}
```

**答えの失われた変更は `WriteOutcomeUnknownException` で投げられます。**
リモートのリポジトリは、`InsertAsync`・`UpdateAsync`・`DeleteAsync`・2 つの `SaveAsync`・無制限バイナリ列の書き込みについて、要求がサーバーに届いたかもしれず答えが届かなかった失敗を包みます。
サーバーは変更をコミットしているかもしれず、書き込みは冪等キーを持たないので、確かめずに書き直すと 2 回適用されることがあります。
`Operation` が呼び出しを名指し、元の失敗は `InnerException` にあります。
包みには `IsUnreachable` が `false` を返すので、上のような切り替えは書き込みを繰り返しません。
もう一度試す前に、行を読み直して変更が行われたかを確かめてください。
何も送る前の失敗は包まず、読み取りはどれも包みません。

直結のリポジトリも、答えが失われた書き込みを DB がコミットしているかもしれない所で同じように包みます：SQL Server の QuickER 版リポジトリと、どのプロバイダの EF Core 版リポジトリです。
自動コミットの文か、その呼び出し自身のトランザクションの COMMIT で起きた、`IsUnreachable` が `true` を返す失敗を包みます。
対象は `InsertAsync`・`UpdateAsync`・`DeleteAsync`・`BulkInsertAsync`・2 つの `SaveAsync`・`ExecuteDeleteAsync`・無制限バイナリ列の書き込み・`ExecuteSqlAsync` です。
接続を開く間の失敗、COMMIT より前の呼び出しのトランザクションの中の失敗（トランザクションは巻き戻ります）、外のトランザクションに加わる呼び出し（Save フックの文脈か、接続が参加した `TransactionScope`。結果は外のコミットが決めます）は包みません。
SQLite とインメモリはプロセスの中で動くので、投げません。

**生成サーバーは、DB を使えなかったときに 503 を返します。**
`IsUnreachable` が `true` を返す DB の例外を含む失敗と、サーバー自身のリポジトリが投げた `WriteOutcomeUnknownException` には、500 の代わりに 503 を返します。
サーバーは 500 と同じくログに記録して `OnServerError` を呼び、メッセージの扱いも `exposeErrorDetails` が同じく決めます。
ほかの失敗は 500 のままです。
DB の例外を含まないネットワークの失敗（フックや手書きの partial が呼んだ HTTP など）も 500 のままにし、サーバーの不具合を一時的な停止に見せません。
クライアントは 503 を答えが来なかったものとして扱います：読み取りは `IsUnreachable` が `true` を返す `RemoteRepositoryException` で失敗し、書き込みは `WriteOutcomeUnknownException` で投げられます。
OpenAPI の説明書はどの操作にも 503 を載せ、要求のタイムアウトは 504 のままです。

**既知の割り切り**

- タイムアウトを守らないドライバは、呼び出しが戻らないことがあり、戻るまで何も判定しません。
  MySql.Data は接続のタイムアウトを過ぎてもサーバーのハンドシェイクを待ち、MySql.Data も ODP.NET もロックを待つ文を `CommandTimeout` で止めません。
  MySQL では、その自動コミットの文がクライアントが諦めた後にコミットしました。
  そうした呼び出しは `CancellationToken` で区切ってください。
- OS の接続のタイムアウトより短い `HttpClient.Timeout` は、接続の試みをタイムアウトで終わらせます。
  これは要求を送った後のタイムアウトと見分けられないので、送っていない書き込みが `WriteOutcomeUnknownException` で投げられます。
- そうした書き込みが行われたかは、DB と時機に依ります。
  SQL Server では、ロックを待つ自動コミットの文の間の接続のリセットがロックの解放と競うので、行が書かれることも書かれないこともあります。
  PostgreSQL と Oracle は書きました。
  COMMIT の答えが届く途中の切断も同じ規則で包みますが、意図して起こせないので、代わりの失敗を入れて確かめています。
- 失敗した書き込みがトランザクションを終える間に接続が切れたとき、生成コードは巻き戻しと破棄の失敗を無視して元の失敗を報告します。
  トランザクションは、セッションが終わるときに DB が巻き戻します。
- DB の規則は Windows と Linux（CI の Ubuntu のランナーで、コンテナの実 DB を相手に）で確かめています。
  ODP.NET は、閉じたポートを 2 つの OS で違うエラー番号で報告します。
  Windows は約 2 秒の後に接続を断り、ODP.NET はリスナーが答えなかったこと（12541）を報告します。
  接続のタイムアウト（50000）か、接続記述子の TRANSPORT_CONNECT_TIMEOUT（12170）がそれより短ければ、先に切れたタイムアウトを報告します。
  Linux はすぐ接続を断り、ODP.NET は断られた TCP の接続（50232）を報告します。
  規則は、どれも答えの来なかった失敗として読みます。
  ほかの OS では確かめていません。
- DB の規則は、MySQL と Oracle のドライバのエラー番号をリフレクションで読みます。
  トリミングして発行したアプリではそのプロパティが削られることがあり、そのときその失敗は答えがあったと判定されます。
  ランタイムのパッケージはトリミングの注釈を持ちません。
- EF Core の再試行の実行戦略（`EnableRetryOnFailure`）は、答えの失われた COMMIT を再試行することがあるので、書き込みが 2 回行われることがあります。
  QuickER が見るのは最後の試行の失敗だけです。
- 呼び出し元が自分で開いた接続を EF Core のコンテキストへ渡したとき、リポジトリは書き込みの後もその接続を開いたままにし、閉じません。
  そうした接続で確かめているのは、成功する書き込みだけです。

### クライアントの登録と HttpClient

**どちらの登録オーバーロードにも keyed 版があり、複数のバックエンドを同時に抱えられます。**
`AddGeneratedHttpRemoteRepositories(serviceKey, baseAddress)` と `AddGeneratedHttpRemoteRepositories(serviceKey, httpClientFactory)` は `I{Entity}RemoteRepository` をサービスキー付きで登録し、方言別拡張が元から持つ keyed 版（`AddGeneratedSqliteRepositories(serviceKey, connectionString)`）と対になります。
ハイブリッド構成はこの形で組みます。
サーバーを HTTP で 1 つのキーへ、ローカル DB をもう 1 つのキーへ登録し、利用側が欲しい方を名指しで受け取ります。

```csharp
services.AddGeneratedHttpRemoteRepositories("server", "https://server:5001/quicker");
services.AddGeneratedSqliteRepositories("local", localConnectionString);

// コンストラクタ引数:
//   [FromKeyedServices("server")] IOrderRemoteRepository remote
//   [FromKeyedServices("local")]  IOrderRepository       local
```

ベースアドレス版が作る共有 HttpClient も同じキーで登録されるため、非 keyed 登録とも別キーとも衝突せず、所有者が DI コンテナである点も非 keyed 版と同じです。
keyed 登録と非 keyed 登録は別の名簿で（keyed 登録は `GetRequiredKeyedService` にしか応えません）、同じキーへ 2 回登録すると後の登録が有効になります。
このキーの上にアプリ全体を組み、サーバーへの届き方を設定で選ぶ例は、[デスクトップアプリで接続先を切り替える](code-generation-backends.ja.md#デスクトップアプリで接続先を切り替える)にあります。

**ファクトリ版が返す HttpClient の所有権は、呼び出し側にあります。**
`AddGeneratedHttpRemoteRepositories(Func<IServiceProvider, HttpClient>)` はリポジトリ解決のたび（スコープ×エンティティ数だけ）ファクトリを呼び出し、返された HttpClient は生成コードも DI コンテナも破棄しません。
共有インスタンスか `IHttpClientFactory` 管理のインスタンスを返してください（毎回 new するとソケットが枯渇します）。
ベースアドレス版は共有インスタンスを 1 つだけ作り、それを DI コンテナが所有します（`ServiceProvider` の破棄と同時に HttpClient も破棄されるため、破棄済み provider から取得したリポジトリを使うと `ObjectDisposedException` になります）。

**ベースアドレス版が作る HttpClient は、タイムアウトを持たず 5 分でコネクションを作り直します。**
`PooledConnectionLifetime`（`SocketsHttpHandler`）を設定しているのは、長命のシングルトンが最初に解決したアドレスを固定し続けず、DNS 変更に追従するためです。
`Timeout` は `Timeout.InfiniteTimeSpan` にしています。
`HttpClient.Timeout` は本文を含むリクエスト全体に掛かるため、既定の 100 秒では大きな blob 転送が途中で切られてしまうからです。
したがって**個々の呼び出しの制限時間は、もともと渡している `CancellationToken` で与えてください**（それがタイムアウトです）。
クライアント全体に有限の期限を持たせたい場合はファクトリ版を使い、自分で構成した HttpClient を渡してください（ファクトリ版の HttpClient は利用者の所有物で、生成コードは設定に手を入れません）。

### HTTP/2 で使う

**生成クライアントは HttpClient に設定した HTTP の版で話し、既定では HTTP/1.1 のままです。**
送る要求はどれも、HttpClient の `DefaultRequestVersion` と `DefaultVersionPolicy` に従います：JSON の要求、blob の読み取り・書き込み・削除、[双方向同期](code-generation-sync.ja.md#http-越しにサーバーへ届く)の要求と blob のコピーです。

ふつうの構成では、サーバーはそのままにして、クライアントの側で選びます。

- **サーバー**：エンドポイントを HTTPS で公開し、Kestrel の既定のプロトコルのままにします。
  HTTP/1.1 と HTTP/2 の両方を受け、接続ごとに ALPN で版が決まります。
- **クライアント**：ファクトリ版で登録し、`DefaultRequestVersion = HttpVersion.Version20`・`DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower` にした HttpClient を渡します。
  HTTP/2 を話せないサーバーとは、失敗せずに HTTP/1.1 で話します。

```csharp
services.AddGeneratedHttpRemoteRepositories(_ => sharedHttp2Client);

// sharedHttp2Client は 1 回だけ作る:
//   new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
//   {
//       BaseAddress = new Uri("https://server:5001/quicker/"),
//       DefaultRequestVersion = HttpVersion.Version20,
//       DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower,
//   }
```

平文の HTTP では版を交渉しないので、HTTP/2 にするには最初から両側をそう設定します：Kestrel のエンドポイントを `HttpProtocols.Http2` だけにし、クライアントは `HttpVersionPolicy.RequestVersionExact` にします。
HTTP/1.1 のままのクライアントはそのサーバーに届きません。

**HTTP/2 が効くのは、1 つのクライアントが多くの要求を同時に出すときや、認証のトークンのように大きなヘッダーの小さな要求を多く送るときです。**
1 つの接続に要求を多重化し、ヘッダーを圧縮します。
ブラウザは 1 つのホストへ HTTP/1.1 の接続を少ししか開かないので、ブラウザのフロントや通知の流れにも効きます。

**よくある構成のいくつかでは、HTTP/1.1 のほうが既定として向いています。**

- サーバーを平文の HTTP で動かしている（HTTP/2 にするには両側を一緒に切り替える必要があります）。
- リバースプロキシが後ろのサーバーと HTTP/1.1 で話す（HTTP/2 が届くのはプロキシまでです）。
- TLS の中身を検査するネットワーク機器があり、HTTP/2 を正しく扱えないことがある。
- 遅延の大きい回線で大きな blob をよく転送する（HTTP/2 のストリームごとの流量の制御で、1 つの転送が遅くなることがあります）。
- 使い方が双方向同期中心で、要求を表ごとに順に送るので、多重化の出番がほとんど無い。

生成クライアントは 1 つの HttpClient ですべての要求を送るので、版の設定は全部の要求に掛かります。
blob だけを HTTP/1.1 で、JSON の要求を HTTP/2 で送りたいときは、要求ごとに版を設定する `DelegatingHandler` をその HttpClient に挟みます（測って必要が見えるまでは、たいてい要りません）。

そのまま当てはまる振る舞いが 2 つあります：サーバーの上限を超えるアップロードは HTTP/1.1 と同じく 413 で断られ、本文の途中でクライアントがストリームをリセットすると障害として記録されることがあります（[運用上の注意](#運用上の注意)）。

### health エンドポイント

`MapGeneratedRemoteEndpoints` は `GET {prefix}/health` も同時にマップし、サーバーが待ち受け始めた時点で本文なしの 200 を返します。
DB には意図的に触らないので、「プロセスが上がっていてエンドポイントがマップされている」ことだけを表します。

クライアント側は `Http{Entity}RemoteRepository.PingAsync` がこれを呼びます。
到達できない事象（接続拒否・DNS/TLS 失敗・HttpClient 自身のタイムアウト・成功以外のステータス）は、すべて例外でなく `false` として返します。
そのため、起動待ちループの条件にそのまま使えます（渡したトークンのキャンセルは例外になるので、呼び出し側のタイムアウトとサーバー停止は区別できます）。

ただし「HttpClient 自身のタイムアウト」は、既定の登録では通らない経路です。
ベースアドレス版が作る HttpClient は `Timeout.InfiniteTimeSpan`（前述）のため、接続だけ受け付けて応答を返さないホストに対しては、`false` を返さず待ち続けます。
待ち続けさせたくない場合は、期限付きの `CancellationToken` を渡す（この場合は `false` ではなく `OperationCanceledException` になります）か、`Timeout` を自分で設定した HttpClient をファクトリ版で登録してください（こちらは `false` で戻ります）。

エンドポイントはグループの一員なので、グループに付けた認可はここにも効きます。
プレフィックスと health ルートは公開定数 `RemotePaths.DefaultPrefix`（`"/quicker"`）と `RemotePaths.HealthRoute` として両側が参照し、値の正本を 1 箇所に保ちます。

### サーバー側の構成と拡張

サーバーファイルは ASP.NET Core の FrameworkReference（`Microsoft.AspNetCore.App`）が必要です（SDK が `Microsoft.NET.Sdk.Web` のプロジェクトなら追加設定は不要です）。
その固定エンジンは共有コードのため、`--use-runtime-packages` では `QuickER.Runtime.AspNetCore` が提供し、参照するのはサーバーファイルを載せるプロジェクトだけです（[ランタイムパッケージ参照モード](code-generation.ja.md#ランタイムパッケージ参照モード--use-runtime-packages)を参照）。

**生成サーバークラスは拡張できます。**
`GeneratedRemoteEndpoints` は `partial` クラスなので、生成物と並べて独自のエンドポイントヘルパを同じクラスへ置けます。
また `static partial void OnServerError(HttpContext, Exception)` フックを別パートで実装すると、エンドポイントが HTTP 500 を返すたびに独自処理（通知・メトリクス・追加ログ）を差し込めます。
組み込みログの後に実行され、実装しなければコンパイル時に呼び出しが消えます。
フック内で例外が起きても隔離され、元のエラー応答を妨げません（フックの例外はサーバーログへ記録して握り潰します）。
同じプレフィックス配下への追加エンドポイントは、`MapGeneratedRemoteEndpoints()` が返す `RouteGroupBuilder` へ直接 Map しても構いません。

### 運用上の注意

**0.x の間はワイヤ形式の互換を約束しないため、クライアントとサーバーは同時に再生成し、同時に配置してください。**
サーバーだけを先に更新しても、不一致はバージョンエラーとして報告されません。
新しいエンドポイントが受け付けなくなったリクエストは、ただの転送失敗（404 や 400）として返ります。
バイナリエンドポイントが自分の出す 404 へマーカーを載せている（後述）のも、クライアントが 404 を一律「データなし」と読まないためです。

**更新系の操作（`Insert` / `Update` / `Save` / `SaveMany` / `Delete`）に、HTTP レベルの自動リトライ（Polly 等）を掛けないでください。**
冪等キーを持たないため、実際には成功したのに応答が返る途中で失われたリクエストを再送すると、二重に適用されます（挿入の重複、あるいは版が二度進んで次回保存が偽の競合になる、など）。
リトライしてよいのは読み取り専用の操作（`GetById` / `GetAll` / 名前付きクエリ）と health エンドポイントなので、ポリシーはクライアント全体でなく、それらへ限定してください。

**クライアントがいなくなった要求には応答を返さず、サーバーの障害としても記録しません。**
クライアントがリセットした接続と、中断された接続は、例外の型で見分けます。
要求の `RequestAborted` が立った後は、取り消し・I/O の失敗・DB の例外もこれに数えます（ドライバはコマンドの取り消しを自分の型で報告します。SqlClient の `SqlException` がその例です）。
このような要求は `QuickER.RemoteServer` のカテゴリに Debug で 1 行だけ記録し、Error のログにも `OnServerError` のフックにも出しません。
それ以外の失敗は、クライアントがいなくなっていても、サーバーの障害（500・ログ・フック）のままです。
クライアントが遅い要求をあきらめるのはふつうに起きることで、その遅い経路で起きた不具合は見えなければならないためです。

**HTTP/2 では、本文の途中でクライアントがストリームをリセットすると、障害として記録されることがあります。**
HTTP/2 はリセットを型を持たない `IOException` で報告するので、見分けられるのは、要求のトークンが既に立っているときだけです。
負荷の下では、失敗を分類した後にトークンが立つことがあり、そのとき要求は 400 か 500 として答えられ、Error のログが残ります。
HTTP/1.1 のリセットは自分の例外の型を持つので、この隙間はありません。

**ホストの要求のタイムアウトで打ち切られた要求には、504 で答えます。**
`RequestTimeouts` のミドルウェア（`AddRequestTimeouts`・`UseRequestTimeouts`・戻り値のグループへの `WithRequestTimeout`）を使うと、タイムアウトが起こした失敗は、取り消しとしてミドルウェアへ返り、ミドルウェアがタイムアウトの状態コード（既定は 504）で答えます。
クライアントはその状態コードの `RemoteRepositoryException` を投げるので、時間切れになった書き込みを「済んだ」と報告することはありません。
応答が始まった後なら、ホストは接続を切り、クライアントには完全な応答でなく途切れた応答が届きます。
本文の受信中にアップロードが時間切れになると、Kestrel が `Microsoft.AspNetCore.Server.Kestrel` のカテゴリに Error を 1 件記録します（「automatic draining of the request body failed」）。
これは、タイムアウトが取り消した本文の読み取りを Kestrel が片づける処理で、生成したエンドポイントの外のものです。
504 はクライアントへ届きます。
`RequestTimeouts` でなく、自分の連結トークンで `RequestAborted` を差し替えるミドルウェアは、クライアントがいなくなったことと見分けられません。
応答が始まる前にそのトークンが立つと、エンドポイントは何も書かずに返るので、ミドルウェアが自分で状態コード（504 など）を設定してください。
設定しなければ本文の無い 200 になり、クライアントはそれを失敗として報告します。
応答が始まった後なら、エンドポイントが接続を切るので、途中で切れたダウンロードが完全なものとして扱われることはありません。

### バイナリ転送エンドポイント（無制限バイナリ列の Stream アクセサ）

無制限バイナリ除外（`--exclude-unbounded-binary-columns`）と併用すると、除外列の Stream アクセサ（`Read/Write{Column}Async`）が HTTP でストリーミング転送されます。
JSON エンベロープ（`POST` + Base64）では巨大 blob のメモリ膨張を避けられないため、これらは意図的に REST 風の第 2 形式（動詞分離・生ボディ・`application/octet-stream`）を使います。
除外列ごとに、次の 3 エンドポイントが生成されます（`{列名}` は C# プロパティ名）。
[計算列](code-generation-columns.ja.md#計算列生成列)には `GET` だけを生成し、`PUT` と `DELETE` には 405 で答えます。

| 動詞・URL | 意味 | 応答 |
|---|---|---|
| `GET {prefix}/{エンティティ}/{列名}?id=` | ダウンロード（本文を宛先へストリーム） | 200＋`application/octet-stream`（空 blob も 200）／行なし・NULL は **404**（クライアントで `false`）／`id` 欠落・不正は **400** |
| `PUT {prefix}/{エンティティ}/{列名}?id=` | アップロード（生ボディ・`Content-Length` 必須） | 成功 **204**／行なし **404**（`false`）／`Content-Length` 欠落（chunked）は **411**／宣言長が上限超過なら **413**／`id` 欠落・不正は **400** |
| `DELETE {prefix}/{エンティティ}/{列名}?id=` | 列を `NULL` へ（`Write(id, null)` 相当） | 成功 204／行なし 404／`id` 欠落・不正は **400** |

- **これらのエンドポイント自身が返す 404 には、`Type` が `"NotFound"` の `RemoteError` 本文が載ります。**
  クライアントで `false` になるのは、この marker 付きの 404 だけです。
  本文なしの素の 404（ベースアドレスやプレフィックスの誤り、消えたルート、プロキシ自身の応答）は「データなし」と区別できないため、クライアントは `RemoteRepositoryException` として送出します。
  設定ミスが空の結果に化けません。
  411 にも同様に `RemoteError` 本文が載ります（`Type` は他の分類済み拒否と同じ `"BadRequest"`）。
- **キーは URL クエリ `?id=`** で運びます（本文は blob 本体に使うため）。
  VO キーは JSON エンベロープと同一規則（内包値）で直列化されます。
- **0 バイトの PUT（空ボディ）と `NULL` 化（DELETE）は、構造的に区別されます**（前者は `Read` が `true` と空、後者は `false`）。
- **宣言長は本文を読む前に検査されます。**
  書き込みは本文を読む前に、宣言された `Content-Length` ぶんの領域を確保します（SQLite は先に `zeroblob(宣言長)` を割り当てます）。
  一方、ホストのサイズ上限は「本文を実際に読んだとき」にしか発火しません。
  そこで宣言長をエンドポイントの実効上限と先に突き合わせ、超過していれば書き込みを 1 度も呼ばずに 413 で拒否します。
  実効上限は次の順で決まります。
  エンドポイント自身のサイズ上限メタデータがあれば、その値です（後述のオプトインは、これで解除します）。
  無ければ、ホストが公開している上限です。
  ホストが上限を公開しない配置（IIS アウトオブプロセス等）では、Kestrel 既定の 30,000,000 バイトです。
  上限を報告できない配置でも、報告できる配置と同じ宣言長を拒否します（任意サイズを黙って受けません）。
  ホストが上限を全体で解除していても、オプトインしていなければこの既定が効くので、これらのエンドポイントでも解除したい場合は、オプトイン（またはグループへのサイズ上限メタデータ付与）を使ってください。
  `?id=` のキーは長さを見る前に復元するので、キーが不正で、長さの宣言が無い（411）か上限を超える（413）要求には、キーの 400 で答えます。
- **バイナリ PUT のリクエストサイズ制限解除はオプトインです**（`MapGeneratedRemoteEndpoints(access, prefix, exposeErrorDetails, allowUnboundedUploads)`）。
  既定は `false` で、上記の上限がこのエンドポイントに効き、超過は 413 で拒否されます。
  GB 級を扱うときだけ `allowUnboundedUploads: true` を渡してください。
  **任意サイズの本文を受けるエンドポイントは DoS 面になるため、`RemoteAccess.RequireAuthorization` との併用を強く推奨します。**
  解除すると宣言長の検査も外れるため、本文を 1 バイトも送らずに、宣言長ぶんの blob 先行確保を毎回させられるようになります（確保はリクエスト失敗時にロールバックされますが、その I/O は消費されます）。
  影響を受けるのはバイナリ PUT のみです（JSON エンドポイントは常にホストの上限のままです）。
  オプトインは戻り値の `RouteGroupBuilder` から上限を付け直せません。
  アップロードのエンドポイント自身に付くので、グループより優先されるためです。
  別の値にする場合は、オプトインせずに、戻り値のグループへサイズ上限のメタデータ（`RequestSizeLimitAttribute` など）を付けてください。
- **要求の本文をバッファリングするホスト（`EnableBuffering`）でも受け付けます。**
  アップロードはバッファリングしたストリームが報告する長さに依らず、本文を今の位置から、宣言された `Content-Length` ちょうどだけ読みます。
  エンドポイントより前で本文の一部を読むミドルウェアは、`Request.Body.Position` を 0 に戻してください。
  戻さないと、アップロードが受け取るバイト数が宣言より少なくなり、失敗します。
- クライアント（`Http{Entity}RemoteRepository`）は、`GET` を `ResponseHeadersRead` で受けて宛先へ O(チャンク) でコピーし、`PUT` は `Content-Length` 付きで送ります。
  非シーク Stream で `length` を渡さない場合は、送信前に `ArgumentException` になります（既存の長さ契約と同一です）。
  本文は直結と同じ長さの検査を通して読みます。
  `length` より先に終わる Stream と `length` を超えて続く Stream は、宣言した本文を送り終える前に `ArgumentException`（`ParamName` は `length`）になり、サーバーは何も保存しません。
  転送に従うために HTTP レイヤが本文を送り直すときは、シークできる Stream を最初の送信の開始位置から読み直します。
  シークできない Stream は 2 回送れないので、転送に従うと `HttpRequestException` で失敗します。
  **渡した Stream の所有権は呼び出し側のまま**で、クライアントは閉じも破棄もしません（直結実装と同じで、実装を差し替えても Stream の扱いが変わりません）。
- **クライアントは、エンドポイントが返す形の成功応答だけを成功にします。**
  `GET` は 200 かつ `application/octet-stream`、`PUT` と `DELETE` は 204 のときだけ成功です。
  それ以外の成功応答はステータスコードつきの `RemoteRepositoryException` になり、そのとき `GET` は宛先へ何も書きません。
  そうした応答はセッション切れをサインインページへ転送する認証プロキシのように、エンドポイントの手前にある別物が返したものです。
  成功と読むと、そのページを blob として保存したり、サーバーに届いていない書き込みを保存済みと報告したりします。
  JSON の操作も同じ理由で期待した JSON でない成功応答を失敗にしています。
  HTTP 越しの双方向同期の blob のコピーも同じクライアントを通るので、同じ規則に従います。
- **`PUT` には `Expect: 100-continue` を付けます。**
  クライアントはサーバーがヘッダーを見るまで本文を送らないので、宣言長が上限を超えるアップロードは、本文を送る前に 413 の `RemoteRepositoryException` になります。
  付けないと、サーバーは本文を読まずに接続を閉じ、その後のリセットで 413 が失われて接続エラーになることがあります。
  サーバーの `100 Continue` を待つ時間はハンドラーの `Expect100ContinueTimeout`（既定は 1 秒）で、過ぎると本文を送ります。
  そのため、`100 Continue` を返さない中継を挟むと、アップロードごとに最大でその時間だけ待ちます。
  待ち時間を変えるには、`HttpClient` ファクトリ版の登録でクライアントを渡し、その `SocketsHttpHandler` に設定してください。
  `Expect` ヘッダーを 417 で拒否する中継の下では、アップロードは状態コード 417 の `RemoteRepositoryException` になります。
- **`WithUnboundedBinary()` / `Query()` / 生 SQL のリモート化はスコープ外です**。

### OpenAPI の説明書（--generate-openapi）

生成のエンドポイントは、ASP.NET Core の OpenAPI のパッケージ（`Microsoft.AspNetCore.OpenApi`）が読むメタデータを持ちます。
操作ごとに、タグ（エンティティのルート名）・要求と応答の型・状態コードを持ちます。
状態コードは、どの操作も 400 と 500、`Update`・`Save`・`SaveMany` は 409、`Save`・`SaveMany` は 422、バイナリ転送のエンドポイントは答える 404・411・413 です。
グラフ保存の操作は説明文も持ちます。
ホストが `AddOpenApi` と `MapOpenApi` を呼ぶまで説明書は出ず、生成コードはこのパッケージを参照しません。
生存確認のエンドポイントと同期のエンドポイントは説明書に載せません（生成のクライアントのための路で、契約ではありません）。

**変換なしでは、スキーマは通信と合いません。**
パッケージはホストの JSON の設定でスキーマを書くので、名前は camelCase・値オブジェクトは `{value, displayValue}`・列挙は数になりますが、通信はどれも違います（[転送されるもの](#転送されるもの)）。
変換なしでは、操作の `operationId` もありません。

`--generate-openapi`（生成ダイアログ：OpenAPI の説明書を生成する）が変換を足します。
HTTP サーバーの生成が要り、無ければ生成時エラーで止まります。
サーバーのファイルの隣に `{ベース名}.OpenApi.g.cs`（分割・層別の出力ではサーバー層の `OpenApi.g.cs`）を出し、拡張メソッド `AddGeneratedRemoteOpenApi` を持ちます。
サーバーを載せるプロジェクトは `Microsoft.AspNetCore.OpenApi` を自分で参照します。
版はターゲットフレームワークと同じ主版（`net10.0` なら 10.0.x、`net11.0` なら 11.0.x）にし、`Microsoft.OpenApi` は直接参照しません：10.0.x は Microsoft.OpenApi 2.x を、11.0.x は 3.x を連れてきます。
同じ生成ファイルがどちらの版でもコンパイルでき、同じ形を説明します。
QuickER のテストが説明書を作って確かめるのは 2.x だけで、3.x ではファイルがコンパイルできることを確かめ、ホストが書く説明書は確かめません。

```csharp
builder.Services.AddOpenApi(options => options.AddGeneratedRemoteOpenApi());

var app = builder.Build();
app.MapGeneratedRemoteEndpoints(RemoteAccess.RequireAuthorization);

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi(); // GET /openapi/v1.json
}
```

変換は説明書を通信の形にそろえます。

- プロパティ名は C# の名前（PascalCase）で、必須の名前も同じです。
- 値オブジェクトは中身の値として、生成器が知る制約と一緒に書きます（文字列の最大長と、decimal の精度とスケールが許す範囲）。
  `OnValidate` に書いた規則は載りません。
- `RowState` と `ConcurrencyMode` は、宣言どおりの名前だけを許す文字列です。
- 生成の型は、ほかのプロパティを許しません（`additionalProperties: false`）。
- 操作の `operationId` は `{タグ}_{操作}` です（例：`Customer_GetById`）。
- `Insert`・`Update`・`Save` の応答の列の値はエンティティごと（`{エンティティ}Values`）に書き、グラフ保存の `Rows` の一覧は、保存が届くすべてのエンティティの行（`{エンティティ}SavedRow`）を並べます。
- 親参照を読む名前付きクエリの行は、その操作のコンポーネント（`{tag}_{query}Row`）で説明します。
  エンティティのスキーマに、読んだ親参照ごとに親のスキーマか `null` を足したものです。
  null の親参照は書かないので、親参照は必須にしていません。
- `GetById` と、1 行か null になりうる値を返す名前付きクエリの本文は `null` になりえます。
- 除外した無制限バイナリ列は値として運ばないので、`null` になりえます。
- `DateTime` は時差なしで運ぶので、`date-time` の format を付けません。
  `DateTimeOffset` は format を付けます。
- `SaveMany` の要求の行は `null` になりえます（サーバーはその行を飛ばし、同じ位置に `null` を返します）。

**説明書は開発中だけ配ってください。**
生成のエンドポイントは信頼できるネットワークの内側が前提で（[認可とネットワーク境界](#認可とネットワーク境界)）、説明書はエンドポイントが届くすべての表と列を並べます。

**説明書から作ったクライアントも、スキーマでは表せない 4 つのことを知っておく必要があります。**

- 大きな数：2^53 を超える `long` と `decimal` は JSON の数で運ぶので、`number` として読む JavaScript のクライアントでは桁が落ちます。
- `DateTime`：時差も `Z` も付けずに運び、サーバーは書かれたとおりに保存します。
- `DateTimeOffset`：時差を必ず付けて送ってください。付けないと、サーバーを動かす PC の時間帯とみなします。
- グラフ保存：`RowState` の意味と、`Rows` を送った行に位置で突き合わせることは[転送されるもの](#転送されるもの)に、競合が答える 409（クライアントは読み直してやり直す）は[エラーの分類](#エラーの分類)に書いてあります。
  グラフ保存の操作の説明文も、同じことを短く書いています。

**同じアプリにエンドポイントを 2 回張ると、2 つの操作が同じ `operationId` を持ちます。**
生成のエンドポイントはエンドポイント名を持たないので、ルーティングは困りません。
説明書の中で一意にするには、プレフィックスごとに別の説明書にします。

```csharp
builder.Services.AddOpenApi("internal", options =>
{
    options.AddGeneratedRemoteOpenApi();
    options.ShouldInclude = description =>
        description.RelativePath?.StartsWith("internal/", StringComparison.Ordinal) == true;
});
```

操作を試す画面（Scalar・Swagger UI など）は別のパッケージです。`MapOpenApi` が配る URL を渡してください。

#### 既知の制限

- 自分のエンドポイントが生成の型を返すと、同じスキーマを共有するので、通信の形で書かれます。
- コンポーネントの並びは、サーバーのカルチャに従います（パッケージがそう並べるためです）。
