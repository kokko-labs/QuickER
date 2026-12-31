# QuickER.Runtime.AspNetCore の詳細：JSON で運ぶ値と OpenAPI の説明書

索引は `src/QuickER.Runtime.AspNetCore/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## 保存の応答は列の値を運び位置で突き合わせる

- Insert / Update の応答（`RemoteInsertResult` / `RemoteUpdateResult` の `Values`）と Save / SaveMany の応答（`RemoteSaveResult.Saved`）が、サーバーのエンティティが保存の後に持つ `[Column]` の値を運ぶ（`RemoteEntityGraph.ReadColumnValues` / `WriteColumnValues`、`RemoteJson.Options`）。
  - 主キー・版を含み、`[UnboundedBinaryColumn]` は除く（クライアントの更新のガードと整合する）。
  - サーバーの Save フックが書いた値と、EF Core が読み戻した値（採番列・計算列）が届く。
- Save の値はキーでなく位置で照合する。
  - 並びは `RemoteEntityGraph.CollectSaveRows`（削除の印の行と null の要素を飛ばしてカスケードの順にたどる）1 つが決める。
  - サーバーは保存の前に一覧を作り、保存の後に `ReadSavedValues` で読む。クライアントは送る前に同じ一覧を控える（`RemoteSentGraph`）。保存の後にたどると、保存が変えたコレクションの分だけずれる。
  - 保存の後も変更を持つ行（フックが飛ばした行・印を付け直した行）は null で、値は `Unsaved` が運ぶ。行の状態の判定には使わない。
- `Saved` に載らない行の値は `RemoteSaveResult.Unsaved`（init プロパティ）が運ぶ。
  - 並びは `RemoteEntityGraph.CollectAllRows`（状態と指定に依らず、カスケードの子をすべてたどる）。値を持つのは、保存の後も変更を持つ行と、削除の印の下で送ったのに保存が残した行（フックが印を外した行とその下。運ばないと次の保存が偽の競合になる）。変更なしで親と消えた行は null（大きい削除で応答が膨らむ）。
  - ガード：`RemoteSaveResponseClientTests.ReadUnsavedValues_CarriesRowsSavedLeavesOut`・`ConcurrencyVoRemoteRuntimeTestsBase`（版・運ばない行）・`IdentityColumnRemoteEfCoreSqlServerRuntimeTests`（採番列）・`response-states-hook-keeps-deleted-*`（列の値）。
- 行の状態と消した行は、値と別の欄が運ぶ。
  - `States`（`CollectAllRows` の並び）は、サーバーの行が保存の後に持つ `RowState`。`Deleted`（位置の一覧）は `SaveResult.Deleted` の行で、フックがサーバーで足した行は載せない。
  - クライアントは、保存が歩いた場所の行だけを、利用者が状態を変えていなければ `States` の値にする（待つ間に列の変わった行は `Updated`。列を変えて「変更なし」へ戻した行も）。歩いた場所は `RemoteGraphShape.ReachedPlaces`（サーバーの `Unsaved` と共用）が `Deleted` と `SkippedRows` の番号で決める（送った状態では、フックが印を付け外しした下を取り違える）。`Deleted` のうち `Removed` で終わる行だけを、保存が残した親から外す。
  - 1 つの実体が 2 か所にあると、サーバーでは別の行になる。状態は次の保存に多くを残すほう（Removed・Updated・Added・Unchanged の順）、列は送った値と違うほうを採る。
  - ガード：シナリオ `response-states-*`・`hook-edit-*`・`hook-before-removes-row-already-asked`（Remote・RemoteEfCoreOnly）、`RemoteSaveResponseClientTests`（`Save_ServerStateMeetsWaitingEdit`・`Save_SameRowTwice`・`Save_OneOfTwoPlacesDeleted`）。
- 版は列の値（`Values`・`Saved`）だけが運ぶ。位置で照合するので、フックが主キーを変えた行にも版が届く。
- 値の欄が無い応答（Insert の `Values`・成功した Update の `Values`・Save の `Saved`・`Unsaved`・`States`・`Deleted`・`SkippedRows`）と、`Saved`・`Unsaved`・`States` の数が合わない応答、`Deleted`・`SkippedRows` の位置が範囲の外か重なる応答は、別の版の QuickER のサーバーの応答として、名指しの `InvalidOperationException`（`RemoteEntityGraph.MismatchedResponse`）で断る。値を捨てて確定すると版が書き戻らず、次の保存が偽の競合になる。
  - ガード：版の書き戻しのシナリオ（`ConcurrencyRuntimeTestsBase` のテスト 1・10・11）をリモートの派生 5 つが流す（列の値から版を抜くと赤）。断る形は `RemoteSaveResponseClientTests`（`Responses_WithoutValues_AreRefused`・`Save_MismatchedValueCount_IsRefused`・`Save_MismatchedUnsavedCount_IsRefused`・`Save_MismatchedRows_IsRefused`）。
- ガード：実装先の一致のシナリオ `remote-save-writes-back-hook-values`・`remote-write-back-by-position`（Remote・RemoteEfCoreOnly）、`IdentityColumnRemoteEfCoreSqlServerRuntimeTests`（採番列が Insert / Save / Update で戻る・Docker）、`RemoteSaveResponseClientTests`（応答を差し替えた HTTP）、`EditModelSaveRuntimeTestsBase` の Before フックのシナリオ（リモートの派生でも流す）、`h3-edit-then-skip-*`・`hook-edit-then-continue-delete`（Remote・RemoteEfCoreOnly の slots）。

## DateTime は Kind を落として運ぶ

- `RemoteJson.Options` は、入れ子の非公開の変換器 `KindlessDateTimeConverter` で DateTime を時差も `Z` も付けない往復書式で書き、tick を保って `DateTimeKind.Unspecified` で読む。DateTime? と配列は System.Text.Json が同じ変換器で扱い、値オブジェクトの中の DateTime は `ValueObjectJsonConverter` が同じ設定で書くので同じに運ぶ。DateTimeOffset には当てない（時差ごと運ぶ）。登録は値オブジェクトの有無の 2 つの枝（`_06_RemoteSaveInfraAndDI.scriban`）の両方にある。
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
    - 歩きは子方向・親参照の区別なく全部のナビゲーションを辿る（参照の等値の訪問済みの集合で循環を止める）。カスケードの子だけを辿ると、グラフ保存の対象にしない印のナビゲーションで Include した子の除外列が値のまま届く。ガード：`CodegenCaseTests` の行 `code-navigation-excluded-from-graph-save`（exec `strip-walks-excluded-children`）。
- EF Core のリポジトリは、印が立っている間だけ、SaveChanges の前に毎回 `KeepStoredUnboundedBinaries`（更新する行の除外列のうち、値が未取得〔null か空〕の列だけを、元の値を今の値にして未変更にする）を通す。送られてくる除外列は未取得なので、全列を書くと保存済みの blob が NULL や空になるため。
  - 値のある除外列は、サーバーの Save フックが入れたものなので書く（要求に載った値は、下の検査がフックの前に断る）。列の全部を未変更にすると、フックの値が保存されないまま成功で返る。
  - null と空の代入は未取得と見分けられないので、保存済みの値を残す（docs と `EnterRemoteRequest` の XmlDoc に書く）。
  - 未取得かの判定は `UnboundedBinaryColumns.IsUnset` の 1 か所だけ（直結の守り・`PreserveUnset`・サーバーの検査・EF Core が通す）。
  - 毎回通すのは、後勝ちのやり直しで保存先の値を元の値として取り込む（`OriginalValues.SetValues`）と元の値が blob に戻り、次の変更の検出が除外列を書き換えた列として扱うため。
  - 挿入は送られた値を書く。直結の EF Core は全列を読み書きする（印が無い）。
- 更新する行の除外列に値を載せた要求は、`RemoteServerEngine.RefuseUnboundedBinaryValues` が、リポジトリと Save フックを呼ぶ前に `RemoteBadRequestException`（400）で断る（`Update`・`Save`・`SaveMany`。文は列の名前と代わりの口だけで、値は出さない）。計算列は断らない（書き込みの SQL が元から外す）。
  - 断らないと、送られた値とフックが入れた値を見分けられず、EF Core のサーバーが古い blob を書き戻す。QuickER 版のサーバーではリポジトリの守りが投げて 500 になる。
  - 見るのは保存が更新する行だけ（挿入・変更なし・削除の行と、カスケードしない保存の子は断らない）。グラフの辿り方は `RemoteEntityGraph.CollectSaveRows` の 1 か所で、クライアントの送信前の守り（`GuardUnboundedBinaryOnSave`）も同じ関数を通す。
  - 同期の送信は除外列を行に載せず、blob をバイナリの口で送るので、この検査に当たらない（HTTP のシナリオ `blob-only-edit-is-journaled-and-uploaded` などが見る）。
- ガード（フックの値と 400）：`BackendParityRuntimeTests` のシナリオ `blob-hook-assigns-*`・`blob-hook-unsets-*`・`blob-wire-assigned-*`、`BinaryColumnRemoteEfCoreSqliteRuntimeTests`（除外列と版だけの表 `scans`）。mutation 実証済み（列の全部を残す・null か空の片方だけを未取得とみなす・検査を口ごとに外す・更新でない行も断る・カスケードを見ないのどれも赤）。
- ガード：実装先の一致のシナリオ `blob-excluded-columns-read-and-write-guard`・`blob-unset-update-from-new-entity-keeps-blobs`・`remote-crud-round-trip`（EF Core のサーバー〔RemoteEfCoreOnly〕）、`BinaryColumnRemoteEfCoreSqliteRuntimeTests`（BinaryFixture・SQLite の EF Core のサーバー）、`BinaryColumnRemoteEfCoreSqlServerRuntimeTests`（ConcurrencyFixture の gadgets.attachment・実 SQL Server で版の古い ForceOverwrite の単一の更新とグラフ保存）、`BinaryColumnRemoteRequestMarkRuntimeTests`（破棄・入れ子・例外・非同期のメソッドから呼び出し元へ戻らない・並行の流れに見えない）。
