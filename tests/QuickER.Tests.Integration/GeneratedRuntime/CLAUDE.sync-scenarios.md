# GeneratedRuntime の詳細：双方向同期のシナリオ

索引は `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## 双方向同期のテスト

### フィクスチャ

- `SyncFixture`：親子 2 テーブル＋版なし子 `sync_notes`（版あり親を FK 参照する混在トポロジ）＋独立の表 `sync_markers`。親テーブルに除外列 `attachment` を持ち、リモートサービス併用の 2 ファイル構成。

### 決定的なシナリオと Theory

- 同期のエンジン（`SyncEngine`）の振る舞いの決定的なシナリオは `SyncModelScenarios.cs` と `SyncModelScenarios.Engine*.cs`・`SyncModelScenarios.HolderKeptByOtherRows.cs`・`SyncModelScenarios.Judge.cs` にある。対象はダウンロード・アップロードの基本・送る操作の決め方・削除伝搬・グラフ保存・後勝ち・競合と ServerWins / LocalWins・外部キー・一意な値の付け替え・割り込み・洗い替え・blob・フック・塊をまたぐ大きい取得・判定役の対照・主キーの付け替え（`SyncModelScenarios.Engine.Rekey.cs`＝`rekey-*`。付け替え先 3 通り × 動かす行の blob の状態 3 通り〔端末が持っている・写し待ちの新しい行・写し待ちの書き直された行〕×〔Collect・LocalWins の上げ・ServerWins の戻し・付け替えの後の写しの失敗〔写し待ちの行だけ〕・送信の失敗〕と、写し待ちを運ぶ腕ごとの行）・適用の試行の上限を超える深い鎖（`SyncModelScenarios.Engine.DeepChain.cs`＝`deep-*`。根を後で書き直す・根が一意な値で保留される・サーバーが鎖を消す・表をまたぐ鎖）。
  - 写し待ちの行の付け替え（`rekey-*-owed-*`）は、前段で写し待ちを作る（新しい行はサーバーの品目 3 を降ろす同期で写しを落とし、書き直された行はサーバーが品目 1 の blob を書き直してから写しを落とす）。前段の終わりに端末の代わりの値（空・前の blob）を表明し、付け替え先の blob が動かした行の本当の blob（サーバーの元のキーの blob）になることを表明する。端末が持っている行 × 写しの失敗は作らない（写すものが無く、仕掛けた失敗が起きない）。腕ごとの行：写す元が無い・届けた後の上書き・`Force` の洗い替え・blob を運ばない ServerWins・blob を捨てる `Force` の洗い替え・写しが試されなかった行・写す元の書き直し・写した後の付け替え・付け替えの前の端末の書き込み・上書きの後の写し待ち（行の名前は `src/QuickER.Runtime.Sync/CLAUDE.md`「無制限バイナリ列」）。乱数の列ではまれにしか出ない（作らない形の宣言 rekey-rows-with-owed-blobs）。
  - 主キーの付け替えの入れ替え（`rekey-swap-through-temporary-key-*` の Collect・LocalWins）は、上げる 2 つの更新が一意な値を入れ替えるので、最初の同期で 2 行とも UniqueValueTakenOnServer を報告し（ModifiedOnServer は出ない）、端末が片方の code を空けた次の同期で行と blob が入れ替わって届くことを表明する。
- 同期のモデルの 4 つの転送（直結・HTTP・実 SQL Server の 3 つの Theory と、HTTP × 実 SQL Server の夜間だけの Fact）が、同じ宣言 `SyncModelScenario.Transports` から行を作り、エンジンの端末（`SyncModelEngineDevice`）で流す。対照の行 `judge-*`（直結だけ。`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-judge.md`「判定役の継ぎ目・台帳・実行ごとの照合」）を除き、どのシナリオも全転送で流れる（サーバー役の口は SQLite の代役も実 SQL Server も同じ点で持つ）。
  - 直結の Theory（`SyncModelRuntimeTests.Scenario_FailsExactlyAsListed`）は、既知の失敗の一覧 `SyncModelKnownFailures.EngineSet`（空）のその行の署名の組どおりに失敗することを表明する。転送の Theory（`SyncModelHttpRuntimeTests.Scenario_MatchesDirect`・`SyncModelSqlServerRuntimeTests.Scenario_MatchesDirect`）と夜間の Fact は、直結の結果と同じ違反（正規化した署名）になることを比べる。
- 直結の結果の使い回し（`SyncModelDirectRuns`）：直結・エンジンの端末で流した結果を、違反の無いものだけ、プロセスの中でシナリオごとに 1 回だけ流し、直結の Theory と転送の Theory が使い回す（エンジンの端末の世界は、同時に並べる数が増えるほど 1 つあたりが遅くなるので、流す世界の数を減らす）。
  - 使い回すのは例外なく終わって違反が 1 つも無い結果だけ。違反のある結果（既知の失敗の行・判定役の対照の行・退行）と例外で終わった実行は使い回さず、呼んだ行ごとに自分で流す（1 つの行の失敗がほかの行の比べ方へ混ざらない）。
  - 鍵は `SyncModelDirectRuns.KeyOf` の 1 か所（世界の組み方の名乗り `SyncModelWorldOptions.Name` とシナリオの名前）。組み方は `SyncModelDirectRuns.Options` の 1 つだけで、シナリオが決めるもの（端末の数・判定役の包み・手の列）は名前で決まる。名前の一覧（`SyncModelScenarios.All`）に無い複製のシナリオは使い回さない。
  - 取り出した結果が頼まれたシナリオのものであることを、結果に持たせたシナリオの参照で確かめ、違えば `InvalidOperationException` で行を赤にする（鍵を誤ると、流していないシナリオの結果で行が緑になる）。
- 直結・HTTP・実 SQL Server の Theory は `SyncModelScenarioParts` が行の番号の余りで 2 つ・4 つ・2 つのクラスへ分けて並列に流す。xUnit は同じクラスの行を並列に流さず、HTTP の行を 1 クラスに置くと直列が同期の Theory の時間を決めるため。
  - 分けたクラス（`SyncSupportAdoSqliteScenarioPart2RuntimeTests`・`SyncSupportRemoteAdoSqliteScenarioPart{2,3,4}RuntimeTests`・`SyncSupportAdoSqlServerScenarioPart2RuntimeTests`）は転送の軸の目印（`ISyncModelTransportTests`・`MatrixAxisValue`）を持たない。軸の値ごとのクラスは本体の 1 つだけ。
  - 実 SQL Server の 2 つの分は、SQL Server の別々のコンテナのコレクション（本体は `SqlServerSecondContainerCollection`・2 つ目は `SqlServerContainerCollection`）に置く。同じコレクションのテストは 1 本ずつ流れるので、同じコレクションに置くと分けた意味が無い（普段の SQL Server のテストの時間の半分以上をこの Theory が占める）。
  - HTTP × 実 SQL Server の決定的なシナリオは、普段の CI で流さず夜間だけ全部流す（普段は実 SQL Server の直結が失敗の注入の行も持つ）。行ごとの Theory でなく、夜間の目印（`NightlyEngine`）を持つ 1 つの Fact `SyncSupportRemoteAdoSqlServerRuntimeTests.Scenarios_MatchDirect_Nightly` が、種の決め方（`SeedSource.Resolve`）のプロファイルが夜間のときだけ全シナリオを並列度 2 で流し、失敗をまとめて報告する。普段のプロファイルで行を出さない Theory はスキップ（スキップ 0 の原則に当たる）になるため。
  - 分ける数とその数のクラスは別々の場所にあるので、`SyncModelRuntimeTests.ScenarioParts_CoverEveryScenarioOncePerTransport` が `SyncModelScenarioParts.Names` を呼ぶ MemberData を反射で集め、転送ごとの行の和が流すシナリオとちょうど一致し重ならないことと、コレクションを持つ分（実 SQL Server）の分けたクラスが別々のコレクションにあることを表明する。mutation 実証済み（実 SQL Server を分ける数を 3 にする・2 つの分を同じコレクションに置く、のそれぞれで赤）。
- 実 SQL Server の転送が見るもの：本物の rowversion の版ガード・`MIN_ACTIVE_ROWVERSION()` の取得の上限・TOP のページング・外部キーエラーの分類・実 `varbinary(max)`・照合順序、それらと失敗の注入・割り込みの点・HTTP のシリアライズ（版の Base64・400 / 409 / 500 の分類）との組み合わせ。
  - SQL Server に固有の事実を期待の手（結果・行・未送信の行の面など）で表明し、Theory は「直結と同じ違反になる」を比べる。
  - SQL Server だけに効く壊れ方は実 SQL Server の Theory が、全転送に効く壊れ方は直結の Theory が拾う。mutation 実証済み。

### 差分ソースの HTTP と実 SQL Server の固有のテスト

- `SyncSupportRemoteAdoSqliteHttpSourceRuntimeTests`：HTTP・CI 常時。SyncFixture の SQLite のサーバー役（`SyncFixtureTestServer`）を in-process Kestrel の向こうへ置き、差分ソースの面でアンカーの Base64 往復・続きの有無・上限・全キー・400 拒否を見る。`ServerDown_SurfacesAsHttpRequestException` はエンジンの端末で、エンジンも HTTP の例外を包まずに伝えることを見る。`CutBeforeResponse_FailsTheSyncAndKeepsItsMarks` は、応答の開始前に打ち切られて本文の無い 200 になる形を、同期の 1 回が使う要求の全部（方式ごと。行の表が全部を持つことは `CutRows_CoverEveryRequestOfASync` が照らす）で流し、同期が失敗し、未送信の印と再開点（Versioned の blob の取得は写し待ちの印）が残り、次の同期でそろうことを見る。
- `SyncSupportAdoSqlServerFixtureRuntimeTests`：NULL を許す一意制約の 2 件（`sync_markers` は SyncFixture にしか無い）。
- `SyncSupportAdoSqlServerKeyPagingRuntimeTests`（Docker・行の表 `SyncKeyPagingRows`＝影響の地図の名前 `table:SyncKeyPaging`・図 `SyncKeyFixture`＝版なしの表だけ）：版なしの表のキー順ページングを、主キーの型（datetime2(7)・datetime・date・datetimeoffset(7)・uniqueidentifier・bigint・decimal(18,4)・varchar(20)・nvarchar(20)・char(20)）× 境目の値の行で、生成の `VersionlessDirectSyncSource` に最初のページから最後まで読ませ、サーバーの全行を `ORDER BY` の順にちょうど 1 回ずつ読むことを見る（batchSize は 1。黙って読み飛ばす形を出す `datetime2-ticks-between-legacy-datetime-steps-in-pairs` だけ 2。varchar・char は、主キーの列の照合順序 × 文字の種類 × batchSize 1・2 の行を足す）。値オブジェクトのキーと HTTP の差分ソース（サーバーで同じ直結のソースを呼ぶ）は作らない（理由はクラスの XmlDoc）。
- `SyncSupportAdoSqlServerKeyCollationRuntimeTests`：主キーの列の照合順序が DB の既定と違う表を端末まで同期し、サーバーの全行が端末にあることを見る。前の版の式で行が抜けた端末が、次の同期で抜けた行を受け取ることも見る。
- `SyncSupportAdoSqlServerComputedBinaryRuntimeTests`：計算列の除外した無制限バイナリがある表（単独・書ける blob と並ぶ形・版あり）を、blob を運ぶ同期で往復させる。SQLite のサーバー役は計算列を持たないので、ここだけが実際に断る。
- `SyncSupportRemoteAdoSqlServerFixtureRuntimeTests`：上限の値の HTTP の往復・版の書き戻しと 409 の競合の収集・NULL の一意な値。
- 端末は `SyncEngineFixtureDevices.cs` の `SyncFixtureEngineDevice`（SyncFixture の 4 表にトリガーを張り、`SqliteLocalRowStore` と `SyncTable` でエンジンを組む口）。サーバーの差分ソースは DI に登録した直結か HTTP の生成の差分ソース。未送信は端末の行の状態の表で読む。
- 生 SQL の `INSERT … RETURNING` が別の接続の読み取りを待つことは `BusyTimeoutDefaultAdoSqliteRuntimeTests.RawSqlReturning_WaitsForReaderOnAnotherConnection` が見る。
- 生成の DI の登録（`AddGeneratedSyncEngine`）の構築時の除外と登録時の断りは、トリガーの確認の表の DI の行（`table:SyncTriggerGuard` の行 `di-*`。`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.sync-triggers.md`「同期のトリガーのテスト」）が見る。

### テストのサーバー役

- サーバー役（SyncFixture の `SyncTestServer*`・`SyncFixtureTestServer`、SyncModelFixture の `SyncModelServer*`、SyncVoFixture の `SyncVoTestServer*`・`SyncVoFixtureTestServer`）はフィクスチャをまたいで 1 つにまとめられない。版の付与とガード・差分の SQL は同じ意味でも、生成型（`IRepository<,>`・`EntityBaseCore`・`SaveConflictException`）がフィクスチャごとの名前空間で別の型になるため。
- 共有しているのは、型引数で共有できる採番の規則（`SyncTestVersionSequence`）と版を付ける包み（`SyncTestServerRepository`）だけ。

### シナリオの操作とモデルの期待

- 決定的なシナリオは、エンジンの事実を期待の操作で表明する（操作は次元表に載せず、乱数の操作の列には混ぜない）
  - `Expect.Pending(端末)`：端末の未送信の行を、状態の面（`IModelDeviceSyncState.ReadPendingAsync`）と端末の表のいまの行から `{表} key={キー} row={present|gone}` の行（表・キーの順）にして表明する（`row` はその行がいま端末の表に在るか）。どの端末のエンジンでも同じ言葉で答えるよう、記録の数・記録の版・書いた blob の列・サーバーがその行を知っているかは載せない。
  - 決定的なシナリオは、端末の状態の表を直接読む期待を持たない。未送信は `Expect.Pending` で、ほかは振る舞いの期待（実行の結果・端末とサーバーの行・その後の同期が送るか）で書く。
  - `ExpectPayloadOp`：書き手（端末かサーバー役）の品目の blob を確かめる（例：サーバーが断った書き込みが行の書き込みで止まり blob を残さない `n6-*`。端末の行が未送信のまま残ることは `Expect.Pending` で表明する）
  - `ExpectLocalRowChangeOp`：実行が自分から変えた行の一覧（`SyncResult.LocalRowChanges`）に、表・キー・理由が載る（`thrown-serverwins-run-hides-settlement` など）
  - 端末の DB の件数やトリガーを見る手は、汎用の `ExpectLocalSqlOp`・`LocalSqlOp` で書く
  - `ModelRefreshOp.ExpectScopeRefusal`：範囲外の行が範囲内の行を参照する洗い替えが断られ、端末の DB が変わらない（`42-refresh-refused-by-rows-outside`）
  - サーバーの他者の操作は、ハーネスの `ApplyOnServerAsync` がサーバー役のリポジトリのグラフ保存での削除も行う（網羅の行のキーだけのスタブ・持っていた実体での削除）
- 例外で終わった後勝ち＋ServerWins の実行でも、モデルは実行前の未送信の行と突き合わせて捨てた行を推定する（`SyncModelRun.SyncAsync` の注入した失敗の catch から `RecordLastWriteWinsSettlementsAsync`）
  - 推定するのは、未送信の変わる印が全部消え、送るものがあり、サーバーの値が送った値でなく、ServerWins がローカルを戻したか、サーバーに行の無い upsert か、実行が DiscardedByServerWins と報告した行だけ（書き込みの履歴の最後の値で比べると、blob だけを書いた品目を「削除を書いた」と取り違える）
  - 送るものが無いのは、行ありで削除だけ・行なしで削除なし・行なしで削除ありでもサーバーがその行を知らない行（状態の面の `ServerKnowsRow` が偽＝行はサーバーに届いていない）。最後の形を推定に入れると、同じ実行のダウンロードが同じキーのほかの書き手の行を降ろしたのを決着と取り違え、根拠のない `3/spurious:*:DeleteRefusedOnServer:no-basis` になる。決まった形の行は `lww-serverwins-unuploaded-insert-delete-on-taken-key-is-not-a-settlement`
- 空の blob の期待（N12）
  - 空の blob を見逃すのは、空でない blob を書いた端末と、消された品目を上げ直した端末（同期の前にサーバーに無く後にある＝挿入の経路・`_recreators`）がすべて、その品目の競合を報告されたか ServerWins に変更を捨てられたときだけ（`_conflictsTo`）
  - blob を書いた後でその品目が削除され作り直されたら、期待値を決めない（`_blobHistoryCut`）
  - 空でない blob の書き手は、書き手がその品目を最後に消した後の書き込みだけから数える（`_blobDeletedAt`。削除の前の書き込み〔初期データを含む〕は削除と一緒に消えた）。上げ直した端末は、上げ直した後のその端末の blob が空でないときだけ数える（写し待ちの代わりの空の値のまま上げ直した端末は書き手でない）。削除の後に空でない書き手が無ければ、空でそろってよい。決まった形の行は `blob-owed-new-row-deleted-on-server-localwins-puts-back-empty-blob`（サーバーの削除で本当の blob が消えた後の LocalWins の上げ直し）。
  - 対照：`SyncModelRuntimeTests.EmptyBlobWithoutConflict_IsStillAViolation`（blob を運ばない実行で上げた新しい行の空の blob は違反）・`EmptyBlobOfRecreatedRowWithoutConflict_IsStillAViolation`（blob を運ばない後勝ちで作り直した行。上げ直した端末の blob は空でないので、数え続ける）
- 遅れている blob と付け替え（`SyncModelRun.BlobBehind.cs`。規則の正本は先頭の remarks）
  - 台帳の控え「遅れている blob」：端末の行はサーバーから届いたが blob の写しがまだの品目。端末の実行の終わりに、端末とサーバーの blob が違い、持ち分が無く、(a) 降ろした行の blob を写す実行（`RunFrame.CopiesBlobs`）の取得がその品目を返し、端末の行がサーバーと同じになったか、(b) 版のガードを外した上書きがその品目の行を届けたときに立てる。取得が返した品目は、サーバー役の取得の口（`SyncModelFaults.AfterFetchAsync`。SQLite の代役・実 SQL Server の包みのどちらも通す）が `SyncModelFaults.FetchedItemsSince` に控える。写しの失敗は最初に読んだ別の品目で当たることがあるので、「その品目の読み出しの失敗」では見落とす（夜間の種 555・763）。状態の表は読まない。
  - 付け替え：遅れている blob の行を動かすと、付け替え先の blob の履歴と持ち分の内容は、付け替えの時点のサーバーの写す元のキーの blob（送るべき blob）にする。その後のほかの書き手の写す元のキーへの書き込み・削除も付け替え先へ写す。照合 3 は、送るべき blob がまだサーバーの写す元のキーにあれば消えたとみなさない（`AwaitsBehindCopy`）。
  - 守り：対照の行 `judge-moved-behind-blob-sent-from-device-is-invented` と、決まった形の行 `rekey-*-owed-*`・腕ごとの行（写した後の付け替え・付け替えの前の端末の書き込み・上書きの後の写し待ち・写しが試されなかった行）。mutation 実証済み（取得の条件・上書きの条件・付け替え先へ端末の値を積む・端末の書き込みで控えを外さない・写す元のキーの書き込みと削除を写さない・持ち分の内容を送るべき blob にしない・実行の終わりにそろっても外さない・照合 3 の免除をいつも真にする〔対照の行 6 本が赤〕・写す元を確かめずに免除する、のそれぞれで赤）。

### HTTP・実 SQL Server の派生

- `SyncModelHttpRuntimeTests`：in-process の Kestrel・生成された HTTP の差分ソースと同期専用のエンドポイント。サーバー側の注入した失敗は 500 で届くので、実行中に失敗が起きたかで見分ける。
- `SyncModelSqlServerRuntimeTests`（Docker）：世界ごとにデータベースを作る実 SQL Server のサーバー役。生成された直結の差分ソース・本物の rowversion。
- `SyncSupportRemoteAdoSqlServerRuntimeTests`（Docker・転送の値 `SqlServerHttp`）：同じ実 SQL Server のサーバー役を in-process の Kestrel の背後へ置き、生成された HTTP の差分ソースでつなぐ。決定的なシナリオは夜間だけ（上の「決定的なシナリオと Theory」）、乱数の種は普段も流す。名前は行列の名前の規則に従う（同期のモデルの仲間の `SyncModel…` は名前の既知の一覧 `RuntimeTestNamingKnown` に載っている）。
- `SyncSupportAdoSqlServerTriggerRuntimeTests`（Docker・転送の軸の目印を持たない）：実 SQL Server のサーバー役の業務の表 6 つに、利用者のトリガー（行ごとに監査の表へ 1 行書く AFTER トリガーと、文ごとに 1 行書く AFTER トリガー。どちらも NOCOUNT なし）を張った世界で、決定的なシナリオが直結と同じ違反になることを比べる（比べ方は `SyncModelSqlServerRuntimeTests.AssertMatchesDirect`、直結の結果は `SyncModelDirectRuns` の使い回し）。サーバー役は `SyncModelSqlServerServer.CreateAsync` の省略できる引数（図の DDL の後に流す文・データベースを消す前に呼ぶ処理）で組む。普段はサーバーへ書く腕を通す 20 本（`SyncSupportAdoSqlServerTriggerRuntimeTests.RegularScenarios`）を流し、夜間は実 SQL Server に流れる全部のシナリオを夜間の目印の Fact 1 つで流す。どの行も、監査の表に両方のトリガーの行が残ったことを表明する（空振りの守り）。行を書き換えるトリガーと INSTEAD OF のトリガーは張らない（作らない形の宣言 `server-rewrite-triggers`・`server-instead-of-triggers`。版の読み戻しと件数は `BackendParitySqlServerRuntimeTests` のケース `user-trigger-sqlserver-*` が持つ）。
- 実 SQL Server のサーバー役は、生成物の外側の包み（`SyncModelFaultingRepository`・`SyncModelFaultingSource`・`SyncModelFaultingBinaryColumns`）で、SQLite の代役と同じ点の失敗の注入と割り込みを起こす（版の採番とガードはしない）。版なしの表（ラベル）の書き手は代役と同じく包まない（書き込みの失敗をラベルの書き込みで使わない）。入口の割り込みと書き込みの失敗は `SyncModelFaults.BeforeServerWriteAsync` の 1 つを両方の包みが呼ぶ。
- どれも端末はエンジンの端末（`SyncModelEngineDevice`）で、次を確かめる。
  - 決定的なシナリオが直結と同じ違反になること。例外は入口・違反の種類・推定した形へ正規化して比べる（`SyncModelSignatures`）。直結の側は `SyncModelDirectRuns` の結果。
  - 乱数の種が既知の失敗（`SyncModelEngineTransports.Known`・空で始める）にしか当たらないこと。種の数は `QUICKER_SYNC_MODEL_TRANSPORT_SEEDS`（既定 10・夜間 200＝`SyncModelSignatures.NightlySeedCount`）と、広い世界の種の `QUICKER_SYNC_MODEL_TRANSPORT_WIDE_SEEDS`（既定 4・夜間 40＝`SyncModelSignatures.NightlyWideSeedCount`）。夜間の数は、100＋20 で流した 3 夜（2026-11-24・25）の実測から倍にした（`tests/QuickER.Tests/TestSupport/CLAUDE.md`「夜間の深い実行」）。乱数の種の Fact はどれも夜間の目印を持つ（`NightlyEngineTrait.Selected`）。網羅は観測と要約だけで、網羅しない組は直結の乱数の種で照合する。実 SQL Server の 2 つのクラスは、どちらの範囲も種の組の余り 0・1 の種（失敗の注入なし）と余り 2・3 の種（失敗の注入の組）を別の Fact で流す（`SyncModelSignatures.SqlServerSeeds`・`SqlServerFaultSeeds`）。
  - 種の番号は続いた番号から取らない（生成器はモード×ポリシーを種を 4 で割った商で 6 組へ順に配るので、続いた 10 種は 3〜5 組しか作らない）。HTTP は開始番号から 5 刻み（`SyncModelSignatures.HttpSeeds`）、実 SQL Server は j 番目が 4j＋(j を 2 で割った余り)（失敗の注入の組は＋2）。`EngineFingerprintDriftTests.SyncModel_TransportSeedsAreRecorded` が、普段と夜間の数のそれぞれで、転送の種が直結の同じプロフィールの種の範囲に入ることと、モード×ポリシーが min(6, 種の数) 組・種の組が取りうる数だけそろうことを、生成器のコンストラクタだけで確かめる。普段の広い世界の 4 種が作らない 2 組は作らない形の宣言（`transport-wide-seed-mode-policy`）。
- SQL Server でだけ起きる既知の失敗は `SyncModelEngineTransports.SqlServerOnly`（空で始める）に置く（HTTP × 実 SQL Server も同じ一覧で比べる）。形は `SyncModelSqlServerRuntimeTests.SqlServerOnly_AreWellFormed` が見る。
- 既知の失敗は `SyncModelKnownFailures` の厳格な一覧（載っているシナリオはその署名の組どおりに失敗しなければ赤・載っていない失敗も赤）で一時的に外し、直したら消す。直結の一覧は `SyncModelKnownFailures.EngineSet`（空。項目を足すときは、エンジンの端末で出た失敗から理由つきで足す）。一覧の形は `SyncModelRuntimeTests.KnownFailures_AreWellFormed` が見る。

### 同期の構成の行列

- `SyncSupportConfigMatrixRuntimeTests`（登録簿 SyncModel/Config・`SyncConfigDimensions`・Docker）は、組める組の全積 238 行を流す（6 因子の水準の全積 480 から、原理的に組めない組＝AddGeneratedSyncSupport × HTTP（HTTP/2 の水準を含む）・キーなしのローカル × キーなしの直結・キーを決めるフック × 直接の挿入を外した数。どちらのフィクスチャもリモートサービスを持つので HTTP の行も両方にある）。軸は次のとおり。
  - 主キーの型：行列の軸 `SyncConfigFixtures`（IntKey＝SyncFixture・VoKey＝SyncVoFixture）。
  - ローカルの登録の形（因子 LocalKey）：キーつき・キーなし・キーなしの登録の後でローカルの接続ファクトリを同じ接続文字列のインスタンスの登録（シングルトン）で登録し直した形（`UnkeyedInstance`。同期の登録より前に登録し直す）。
  - サーバーの差分ソース：直結の keyed / 非 keyed・HTTP の baseAddress / HttpClient ファクトリ / HttpClient ファクトリで HTTPS のサーバーへ HTTP/2 で送る形（`HttpClientFactoryHttp2`）。
  - AddGeneratedSyncSupport か分けた登録（差分ソースと `AddGeneratedSyncEngine`）。
  - キーを決める Before フックの有無。
  - 書き込みの経路（因子 Via）：直接の挿入・グラフ保存・`GraphRemoveParentWithNewChild`・`GraphViaExcludedParent`。
- 同期の登録は、ローカルの接続ファクトリを開くたびの確認つきの包みに差し替えて `SyncEngine` を組む。ローカルの書き込みは同期する表のトリガーが記録し、未送信はエンジンの未送信の一覧で読む。トリガーと状態の表は包んだ接続ファクトリの最初の接続で張られるので、ローカルの DB にはスキーマだけを先に作り、行は包んだ接続（リポジトリ）でだけ書く。
- 流れは「登録 → 解決 → 登録の形の検査 → 新しい行を同期 1 回で上げる → サーバーの新しい行を 1 回で降ろす → 洗い替え 1 回で両方の行がそろう」。
  - 解決はスコープを検査するプロバイダ（`ValidateScopes = true`）の、行ごとのスコープの中で行う（シングルトンがスコープのサービスを掴む登録の形を断る）。
  - 洗い替えの段は登録の形ごとに洗い替えが例外なく通り、両方の行がローカルにそろうことを見る（今の 2 つのフィクスチャは木の図。表どうしの循環は同期のモデルの決定的な行 `refresh-*-foreign-key-cycle*` が 4 つの転送で見る。図の形の軸は足していない）。
  - 登録の形（`SyncConfigFixtures.RegistrationProblems`）：ローカルの接続ファクトリは開くたびの確認つきの包み（`ObservedSqlConnectionFactory`）／ローカルの注文と明細のリポジトリは SQLite の側の生成の Repository の型そのもの（何にも包まない。構築時に除外した親の表も）／差分ソースは転送経路の型（HTTP は HttpSyncServerSource・直結は DirectSyncSource）／サーバーのリポジトリは SQL Server の側の生成の Repository の型そのもの・サーバーの接続ファクトリは包まない／ローカルの接続を 1 回開いた後、トリガーは除外していない同期する表にだけ在る。リポジトリは生成の型と解決した型が同じかで見る（包みで登録すると食い違う）。
  - 2 回目の同期が降ろすのはその 1 行だけ（表ごとの再開点）。
  - `GraphRemoveParentWithNewChild` は、新しい親をグラフ保存で書いて同じ流れを通した後に段を 1 つ足す：上げ下げした 2 つの親に、キーの無い新しい子を足して親を消すグラフ保存（単数と複数の SaveAsync）と、新しい子だけを MarkRemoved したグラフ保存を流し、未送信は 2 つの親の削除だけになり（新しい子は DB のどの行も消さないのでトリガーが記録しない）、後勝ちの同期 1 回でサーバーから親が消えて未送信が残らないことを見る。IntKey は消す親の下に、サーバーに同じキーの行がある新しい版なしの子（`sync_notes`）も入れ、サーバーのその行が残ることを見る。
  - `GraphViaExcludedParent` は、親の表を `excludeFromSync` に入れた登録（Support・Split の両方）で、同じ流れを同期する子の表（明細）で流す。親はテストがサーバーとローカルへ直接入れ、除外した親の直接の挿入と更新が未送信に何も残さないこと、除外した親を書き換えて子を足すグラフ保存が子の表だけを未送信にすること、子が同期 1 回で上がりローカルに残ることを見る（未送信の一覧はエンジンの表の行だけを返すので、除外した表に記録の仕組みが無いことは登録の形の検査のトリガーの表明が受け持つ）。
  - サーバーの DB は全部の行で共有するので、この 2 つの水準はサーバーに足した補助の行を行の終わりに消す（後の行の最初の同期と洗い替えが、親の無い行を降ろさないようにする）。キーは行ごとに 3 つ（ローカルの新しい行・サーバーの新しい行・補助の親）。
  - HTTP/2 の水準（42 行）は、フィクスチャごとに 1 つの HTTPS の Kestrel（`TestHttpsCertificate`＝テストの中で作る自己署名の証明書・Kestrel の既定のまま HTTP/1.1 と HTTP/2 を ALPN で交渉する）を共有し、HttpClient のファクトリが HTTP/2・`RequestVersionOrLower` の HttpClient（`TestHttpsCertificate.CreateHttp2Client`）を返す。洗い替えの後、親を消す段より前に、ローカルの新しい行（ローカルのリポジトリ）とサーバーの新しい行（サーバーのリポジトリ）に親の表の除外した無制限バイナリ列を書き、`IncludeUnboundedBinary` の同期 1 回でそれぞれの側が相手の内容を持つことを見る（親の表を除外した `GraphViaExcludedParent` の 12 行は、同期する表に除外列が無いので流さない）。行の終わりに、その行の間に HTTPS のサーバーへ届いた要求（外側のミドルウェアが記録する `SyncConfigRequestLog`・共有のサーバーなので行の前の件数から後ろだけを見る）がどれも `HTTP/2` で、同期の専用のエンドポイント（`SyncCeiling`・`SyncChanges`・`SyncKeys`）・CRUD と保存の書き込み・（blob の段を流した行では）blob の PUT と GET を含むことを確かめる（`SyncConfigFixtures.Http2Problems`）。
- 既知の失敗は KnownCaseLedger で、今は空。行の由来の指摘は行に残す。
- 網羅しない組の一覧は空。VoKey×HTTP は SyncVoFixture にリモートサービスを足して流す。
- 根拠の範囲（図の同期の対象にしない印の表を書き込みの経路の水準に足さない理由）
  - 確かめた箱：ガード（`SyncLocalTrackingGuard`）を組むのは `AddGeneratedSyncEngine` の 1 か所で、`AddGeneratedSyncSupport` はそれを呼ぶ（生成の SyncFixture.g.cs）。印の表は記述子を持たず、転送（直結・HTTP）と登録の形（キーつき・キーなし・インスタンス）の分岐はどれも記述子の表だけを扱うので、印の表を通る枝が無い。印の表の記録しないことと片付けは、トリガーの確認の表の DI の行（`di-diagram-flagged-*`）が 1 つの登録の形で見る。同期する親のグラフ保存が一緒に書いた印の子が記録されないことも同じ行が見る（記録はトリガーだけが作る）。
  - 覆わない箱：印の表 × 転送 × 登録の形の積（上の理由で枝が無いと判断し、流していない）。印の付いた親のグラフ保存（同期する子を印の親の下に足す形）は、この図では作れない（印の表 sync_drafts は sync_orders の子で、子を持たない。sync_settings は独立）。同じ形は `excludeFromSync` の親の水準 `GraphViaExcludedParent` が見るが、印の親の図は持たない。
- mutation 実証済み。

### 割り込みの点

- 同期・洗い替えの実行の名前つきの時点（`ModelInterruptPoint`）で、実行と別の流れから書き込みを 1 回差し込む。書き手（`SyncModelScenarios.InterruptWriter`）はその端末（ローカルの書き込み）かサーバーの他者（サーバーへの書き込み）で、1 つの割り込みに書き込みを順に並べられる。操作は `ArmInterruptOp`、仕組みは `SyncModelFaults.InterruptAsync`（呼ぶのはサーバー役の包み＝SQLite の代役と実 SQL Server の両方）。
  - 時点：サーバーへの行の書き込みの直前／差分・ページ・キーの取得の直前／取得が 1 行以上を返した後でエンジンがそのバッチを適用する前。
  - 別の流れは `ExecutionContext.SuppressFlow` の下の `Task.Run`。実行の流れの状態を引き継がない（アプリの別の流れの書き込みと同じ）。
- 点はどれも、エンジンが端末の DB のトランザクションを開いていない時点（サーバーを待つ間）に置く。端末の割り込みの書き込みは端末の DB の書き込みのロックを待つので、適用のトランザクションの中に置くと待ち合って止まる。上限 30 秒で待つのをやめ、`interrupt/deadlock` の違反にする。端末の書き手もサーバーの他者も、同期と洗い替えのどちらにも差し込む（洗い替えはサーバーへ書かないので、サーバーへの書き込みの直前の点には来ない）。
- 割り込みの書き込みは通常の書き込みと同じ経路（`SyncModelRun` の `WriteAsync`）で、書き手の操作として履歴へ積む。
- 仕掛けたのに点に来なかった割り込みは `interrupt/not-fired:{点}` の違反にする（黙った空振りの守り）。
- 決まった形のシナリオが仕掛けたのに起きなかった失敗（`ArmFaultOp` の種類・空の取得・フックの blob の書き込み）も、シナリオの終わりに `fault/not-fired:{種類}` の違反にする（`SyncModelFaults.PendingFaults`・`FinishAsync` の `requireArmedFaultsFired`）。失敗の口がサーバー役から外れても結果が同じになる行（失敗の後のやり直し・根拠の判定の after-fault の行など 29 行）が、黙って緑になるのを防ぐ。乱数の種と網羅の行は確率で仕掛けるので対象外。サーバー役の包み（SQLite の代役・実 SQL Server）の入口を外すと、失敗の口を使う行すべてが `interrupt/not-fired` か `fault/not-fired` で赤になる（mutation 実証済み）。
- 端末の書き手の行は点 3 × ポリシー 2（Collect・ServerWins）× 前段 4（更新・削除→作り直し・削除・blob の書き込み）× 割り込みの書き込み 3（更新・削除・作り直し）のうち起こり得る 35 行＋フォルダーの `d1-folder-recreate-delete` の 1 行。
  - 外す組は原理的に起こり得ないものだけ：行が無いのに更新・削除する組・行があるのに作り直す組（`SyncModelScenarios.IsPossibleInterruptShape`）と、ServerWins × サーバーへの書き込みの直前（Versioned＋ServerWins はサーバーへ書かない＝`IsPossibleInterruptPoint`）。
  - Collect の行の名前は `interrupt-{点}-{形}`、ServerWins の行は `-serverwins` を付ける。ServerWins の行はサーバーの他者が別の品目を変え、取得が 1 行以上を返す点にも来るようにする。
  - `interrupt-BeforeServerWrite-delete-recreated`・`interrupt-BeforeServerWrite-recreate-deleted`（計画した削除を送る前の作り直し）・`interrupt-*-update-blob-written-serverwins`（ServerWins の実行中の blob を書いた行の更新）・`interrupt-*-recreate-deleted-serverwins` もこの網の行。
- 端末の書き手の洗い替えの行は 22 行。洗い替えはサーバーへ書かないので、点はサーバーへの書き込みの直前を外した 2 つ（`SyncModelScenarios.IsPossibleRefreshInterruptPoint`）。洗い替えは競合ポリシーを読まないので、ポリシーの軸を持たない。
  - 前段ありの `Force` の洗い替え（宣言 `SyncModelScenarios.RefreshForceInterruptCells`・名前 `interrupt-{点}-{形}-refresh-force`）：同期の行と同じ 7 つの形 × 点 2 ＝ 14 行。前段の未送信があると `Force` なしの洗い替えは取得の前に断るので、割り込まれる実行は `Force` の洗い替え（blob を運ぶ）。品目 701 の編集と品目 702 の前段の後、702 への割り込みの書き込みを点に仕掛ける。701 はサーバーの行で置き換わって未送信が外れ、割り込みの書き込みで連番の進んだ 702 は前段と割り込みの書き込みの後の端末の内容（blob を含む。削除なら行が無い）のまま未送信で残る。洗い替えの結果の捨てた数は実際に捨てた 701 の 1 つだけ（`discarded-changes=1`）を表明する。
  - 前段なしの `Force` なしの洗い替え（宣言 `SyncModelScenarios.RefreshCleanInterruptCells`・割り込みの書き込みは `SyncModelScenarios.InterruptCleanWrite`・名前 `interrupt-{点}-{update|delete|insert|delete-gone-on-server}-clean-refresh`）：4 つの書き込み × 点 2 ＝ 8 行。未送信の無い端末で洗い替えを流し、途中で端末が 702 を更新・削除するか、サーバーに無いキー 705 の品目を作るか、洗い替えの前にサーバーの他者が消しておいた 702 を消す。洗い替えは断らずに終わり（`discarded-changes=0`）、サーバーに無い 705 を消さず、サーバーにも端末にも無い 702 の未送信の削除の状態も消さない。
  - どちらも、洗い替えの直後に途中で端末が書いた品目が端末の内容のまま未送信で残り（`Expect.Pending`・行・blob）、続く Collect の同期がその内容を競合なしに上げて未送信が無くなることを表明する。
  - 小さい塊の端末では、この 22 行の洗い替えは 1 回で全部の道を通る（割り込みが、塊へ入るかの判定より先に未送信を書くため）。
- サーバーの書き手の行（`SyncModelScenarios.ServerInterruptCells`）は点 2（取得の直前・取得の後で適用の前）× ポリシー 2 × 前段 3 × 割り込みの書き込み 2（更新・削除）× 実行の種類 2（同期・洗い替え）× 後段 2（次の同期・編集してから同期）× その後の失敗 2（なし・次の取得の失敗）のうち起こり得る 80 行。名前は `interrupt-server-{点}-{前段}-{書き込み}-{後段}[-fetch-fails][-serverwins][-refresh]`。
  - 前段：`parent-after-child-selfref`（端末に無いフォルダー p とその子 c。バッチで c が p より前に来る）・`parent-after-child-cross-table`（対照：p と p の下の品目。親の表が先に降りる）・`unique-holder-after-taker`（端末のフォルダー h が名前を手放し、別のフォルダーが取り、h をもう一度更新する。バッチで値を取る行が h より前に来る）。
  - 削除の書き込みは、サーバーの外部キー（NO ACTION）が受け付けるよう、子フォルダーを null の親へ・品目を別のフォルダーへ移してから対象の行を消す。
  - 外す組：サーバーへの書き込みの直前の点（端末が送るものの無い形なので来ない）と、削除 × 編集してから同期（消した行は端末で編集できない）と、次の取得の失敗の窓が無い組。`SyncModelScenarios.IsPossibleServerInterrupt`。
  - 次の取得の失敗（`ServerInterruptFault.NextFetchFails`）は、割り込みの書き込みの後でその端末に取得の失敗を仕掛け（`ArmInterruptOp` の `ThenArm`）、割り込まれた同期のバッチの大きさを 2 にする。同期は取得の後の点のバッチ（割り込みより古い写し）を取得してから、同じ表の次のバッチの取得で例外になる（`ExpectThrowOp`）。この水準は窓がある組（取得の後の点・更新・同期）にだけある：取得の前の点は割り込みの後に取得したバッチが新しい写しを持ち、削除は対象の行が残らず、洗い替えは同期と別の経路。
    - 次の取得の失敗 × 前段 `parent-after-child-*` × 編集してから同期も起こり得ない組として外す：対象の行（フォルダー 800）は前段でサーバーに作られて実行の前の端末に無く、取得が失敗した 1 回で全部の道の実行は何も適用しないので、実行の後も端末に無く編集できない（前段 `unique-holder-after-taker` の対象の行 820 は初期データにあって前から端末に在る）。この外し方は「取得が失敗した 1 回で全部の道の実行は何も適用しない」という仕様に依り、仕様は `table:SyncEngineFixed` の行 `sync-fetch-failure-leaves-device-as-before`・`refresh-fetch-failure-leaves-device-as-before` が守る。塊を確定した後に次の取得が失敗する窓は塊ごとに確定する経路にだけあり、`table:SyncEngineFixed` の行 `chunk-failure-between-chunks-keeps-first-chunk-and-next-sync-resumes`・`chunk-failure-after-carry-keeps-resume-point-before-carried-row`・`chunk-stale-row-then-fetch-failure-then-device-edit-collect-reports-conflict`・`chunk-stale-row-then-fetch-failure-then-device-edit-serverwins-restores` が持つ。
  - 後段の期待は期待の操作で表明する（汎用の「消失なし」は、端末の編集がサーバーの新しい内容を競合なしに上書きする形を拾えない）。取得の後の点の更新は、次の同期が内容ごと降ろす（downloaded=1）・Collect の編集は ModifiedOnServer の競合。取得の前の点は、次の同期は何も降ろさない・Collect の編集はそのまま上がる。ServerWins の編集は点に依らず捨てられてサーバーの内容に戻る。削除は次の同期の後に対象の行が端末に無い。次の取得の失敗の行は、降ろした数が前段で違うので、降ろした数を見ずに内容で見る。
  - 書き手ごとの行の宣言（端末の書き手の同期の 35 行・洗い替えの 14 行と 8 行・サーバーの書き手の 80 行）が起こり得る組をすべて含み、行の同期がそのポリシーで流れ、サーバーの書き手の行の割り込まれる実行が宣言の種類であることは `SyncModelRuntimeTests.InterruptScenarios_CoverEveryPointAndShape` が表明する（外す規則はテストの中で書き下ろす）。
  - この網の行は 4 つの転送すべてで流れる（HTTP × 実 SQL Server は夜間）。洗い替え × `unique-holder-after-taker` × 更新 × 取得の前の点の 4 行は、期待の手 `WhenServerFixesCeilingOp` の固定する側の枝で「洗い替えの直後の端末に対象の行の新しい内容がある → 次の同期は何も降ろさない（downloaded=0）」を表明してから、同じ後段へ進む（上限を実行の始めに固定するサーバー役では割り込みの版が洗い替えの最初の取得に入らないが、エンジンは表を空にしないので、値を取る行がまだ値を持つ対象の行で保留され、上限を取り直したもう 1 回の取得が新しい版を同じ洗い替えに入れる）。
- 割り込みは乱数の操作の列に入れない。生成器は毎歩実際の DB を読んで操作を選ぶので、派生の乱数で割り込みを選んでも既存の種の列が変わる。入れるなら別の種の列にする。
