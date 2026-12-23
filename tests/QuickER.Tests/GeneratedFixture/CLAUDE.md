# 固定フィクスチャ

生成テンプレートを変えたときに再生成する固定フィクスチャの用途と、同じ再生成のコマンドで書き直されるものを書く。
再生成のコマンドと、照合のテスト（`ClaudeMdParityTests`）が見るフィクスチャとドリフトテストの名前の一覧は、ルートの `CLAUDE.md`「生成テンプレートと固定フィクスチャ」にある。
差分の行が守る規則は、生成されたコードの実行時の振る舞いなら `src/QuickER.Runtime/CLAUDE.md` の「読む順」から、表ごとの出力の形なら `src/QuickER.CodeGen.CSharp/CLAUDE.md`、名前付きクエリなら `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`、部品ごとの注意は `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/CLAUDE.md` から入る。

## フィクスチャの一覧

各フィクスチャの用途と主に使うテスト。

- GeneratedFixture.g.cs：SQL Server の全カバレッジ
- PortableFixture.g.cs：方言可搬な EF Core 単独出力
- SqlitePortableFixture.g.cs：SQLite 方言の QuickER 版 Repository＋EF Core の併存
- MultiTargetPortableFixture.g.cs：sqlserver/sqlite マルチターゲットの QuickER 版 Repository・keyed DI（自己参照の nodes を含む＝IncludeGraph の edge-skip。マルチ辞書の多重定義で生成）
- InMemoryFixture.g.cs：インメモリ Repository（自己参照の nodes・空の値の EditModel の表 blank_codes / blank_probes を含む）
- QueryFixture.g.cs：名前付きクエリ入りの SQLite 方言＋EF Core＋InMemory（customers→orders→order_lines の 3 階層と自己参照の nodes。一緒に取るナビゲーションのクエリ GetByCustomerWithCustomer・FindWithCustomerAndLines を含む＝EditModel の表の em-parent も使う）
- RemoteContractFixture.g.cs：QueryFixture と同一図で GenerateRemoteContracts=true
- RemoteServiceFixture：同図で GenerateRemoteServices=true・GenerateOpenApi=true。本体＋RemoteServiceFixture.RemoteServer.g.cs＋RemoteServiceFixture.OpenApi.g.cs の 3 ファイル構成（サーバーファイルの実コンパイルで ASP.NET Core 参照を検証。OpenAPI の変換は説明書の承認ファイルと通信の照合が使う）
- OpenAPI の説明書の承認ファイル（.g.cs でない・eol=lf）：RemoteServiceFixture.openapi.json（変換つき・通信の形まで固定）・SyncFixture.openapi.json（変換なし・路と操作と状態コードと、同期と生存確認の路が無いことだけを固定）。OpenApiDocumentDriftTests が、フィクスチャのエンドポイントを張った Kestrel から説明書を作って照合する
- BinaryFixture：ExcludeUnboundedBinaryColumns=true の SQLite 方言＋EF Core＋InMemory＋リモート。親参照の Include のクエリ GetByDocumentWithDocument を持つ（読んだ親の除外列を運ばない＝BinaryColumnRemoteEfCoreSqliteRuntimeTests）。本体＋BinaryFixture.RemoteServer.g.cs の 2 ファイル構成
- SqlServerBinaryFixture：BinaryFixture と同一図の SQL Server 方言版（QuickER 版 Repository＋リモート・図は BinaryFixtureDefinition.Build()）。本体＋SqlServerBinaryFixture.RemoteServer.g.cs の 2 ファイル構成（BinaryColumnAdoSqlServerRuntimeTests・ConcurrencyRemoteAdoSqlServerRuntimeTests）
- BinaryVoFixture.g.cs：VO 有効 × 無制限バイナリ除外 × EditModel/Mapper の最小構成（vault_items・SQLite 方言＋インメモリ。BinaryColumnEditModelAdoSqliteRuntimeTests・BinaryColumnEditModelInMemoryRuntimeTests）
- ConcurrencyFixture：rowversion 列 × VO の SQL Server 方言＋EF Core＋InMemory＋リモート。本体＋ConcurrencyFixture.RemoteServer.g.cs の 2 ファイル構成（gadgets / gadget_notes・除外列 attachment・kits / kit_parts の代替キー・tags / tag_links の代替キー・manuals / manual_pages の代替キーと manuals の除外列 body（書ける列が代替キーと除外列だけの親子）・キーと表名の形の親子 3 組＝GuidKey の vouchers・binary(4) の主キーの badges・dbo.zones・文字列と binary(4) の主キーに行バージョンと除外列を持つ folios・seals（Save フックの blob の版の読み直しを行で絞る形）・キーでない列の名前が id・original_row_version の親子 things・thing_parts（UPDATE のパラメータ名）。ConcurrencyVo{InMemory,AdoSqlServer,EfCoreSqlServer,RemoteInMemory}RuntimeTests・BinaryColumnRemoteEfCoreSqlServerRuntimeTests・BackendParitySqlServerRuntimeTests・SaveHookAdoSqlServerBinaryWriteRuntimeTests）
- MultiTargetRowVersionFixture.g.cs：rowversion 列 × sqlserver/sqlite マルチターゲット（sync_items。MultiTargetRowVersion{,AdoSqlite}RuntimeTests）
- SqliteValueConversionFixture.g.cs：SQLite 方言 × VO の最小構成（time_probes。ValueConversionAdoSqliteRuntimeTests）
- UniquenessSqlServerFixture.g.cs：QueryFixture の図の SQL Server 方言（自由 SQL は `Build()` が `sqlserver` キーの SQL を足し、IN の展開の置換の境界のクエリ GetByIdsBoundaryRaw を足す。UniquenessCheckAdoSqlServerRuntimeTests・IncludeGraphAdoSqlServerRuntimeTests・NamedQueryRawSqlAdoSqlServerRuntimeTests・NamedQueryIncludeAdoSqlServerRuntimeTests）
- SyncFixture：双方向同期 × マルチターゲット × リモートサービス。本体＋SyncFixture.RemoteServer.g.cs の 2 ファイル構成（sync_orders / sync_order_lines / 版なしの sync_notes / 独立の sync_markers / 同期の対象にしない印の sync_drafts〔sync_orders を参照する端末だけの子〕・sync_settings〔版なし〕。SyncSupportRemoteAdoSqliteHttpSourceRuntimeTests・SyncSupport{AdoSqlServer,RemoteAdoSqlServer}FixtureRuntimeTests）
- SyncVoFixture：VO × 双方向同期の最小構成（rowversion 列は NOT NULL 宣言）。本体＋SyncVoFixture.RemoteServer.g.cs の 2 ファイル構成（`table:SyncEngineFixed` の行 `sync-vo-*`）
- SyncModelFixture：同期のモデルベーステストの図（model_folders / model_labels / model_items / model_events・すべて NO ACTION・表どうしの循環 model_folders.pinned_item_id → model_items）。本体＋SyncModelFixture.RemoteServer.g.cs の 2 ファイル構成（SyncModelRuntimeTests）
- SyncKeyFixture.g.cs：版なしの表だけの双方向同期 × sqlserver/sqlite マルチターゲット（主キーの型ごとの 9 表＝datetime2(7)・datetime・date・datetimeoffset(7)・uniqueidentifier・bigint・decimal(18,4)・varchar(20)・nvarchar(20)。キー順ページングの境目を実 SQL Server で流す SyncSupportAdoSqlServerKeyPagingRuntimeTests＝`table:SyncKeyPaging`）
- IdentityColumnFixture：非主キーの採番列 × SQL Server 方言＋EF Core＋リモート。本体＋IdentityColumnFixture.RemoteServer.g.cs の 2 ファイル構成（IdentityColumn{SqlServer,EfCorePostgreSql}RuntimeTests・IdentityColumnRemoteEfCoreSqlServerRuntimeTests）
- ComputedColumnFixture.g.cs：計算列 × sqlserver/sqlite マルチターゲット（ComputedColumn{AdoSqlite,AdoSqlServer}RuntimeTests・ComputedColumnAdoSqliteDiagramDdlRuntimeTests）
- TranslatorParityFixture.g.cs：マルチターゲット＋InMemory で式の翻訳・引用・キー照合を C# の意味論と突き合わせる図（予約語の列名 `group`・閉じ角括弧の列名 `x]y`・固定長の `nchar(10)`・列の型より細かい値と比べる `date`・`datetime2(2)`・`time(2)`・`varchar(20)`・1/300 秒の刻みで読み戻す `datetime`・分ちょうどの値を持つ `smalldatetime`・予約語の表名 `order`・bigint の主キー×int の外部キー〔SQL Server はこの外部キー制約を作れないので `BuildWithoutCrossTypeForeignKey` の図で DDL を作る〕・キー列だけの表・浮動小数点の `float` と `money` の列・子の表 `probe_notes`〔Include のある取得の並び替えと、`[` で始まる列名 `[memo` の BulkInsert〕。TranslatorParityRuntimeTestsBase と TranslatorParity{AdoSqlServer,AdoSqlite,InMemory}RuntimeTests）
- TranslatorParityEfCoreFixture.g.cs：TranslatorParityFixture と同じ図（`BuildWithoutCrossTypeForeignKey`）の SQL Server 方言＋EF Core 単独（述語の表を EF Core 版で流す。TranslatorParityEfCoreSqlServerRuntimeTests）
- TranslatorParityVoFixture.g.cs：TranslatorParityFixture の図の probes と probe_notes だけを値オブジェクトありで生成したマルチターゲット＋InMemory（同じ DB の表を値オブジェクトの列として読み、値の束縛の生成の表の列の側の形 `value-object` を流す。TranslatorParityRuntimeTestsBase）
- TranslatorParityEfCoreVoFixture.g.cs：TranslatorParityVoFixture と同じ図の SQL Server 方言＋値オブジェクトあり＋EF Core 単独（値オブジェクトの列の行を EF Core 版の SQL Server・SQLite で流す。PostgreSQL・MySQL・Oracle は方言切替で写した図から実行時に同じ形で生成する。TranslatorParityEfCoreRuntimeTestsBase）
- BackendParityFixture：実装先どうしの一致の SQLite 方言＋EF Core＋インメモリ＋リモート（VO・除外 blob・キーと表名の形の親子 3 組＝GuidKey の tokens・binary(4) の主キーの blobs・main.regions・顧客の 1 対 1 の子 customer_profiles＝一意な外部キー・ON DELETE CASCADE・グラフ保存の子。行バージョンは持たない）。1 対 1 の子を読むクエリ 3 本＝顧客の FindWithProfile・ListWithProfile とプロフィールの ListProfilesWithCustomer（顧客の親参照）（one-to-one-* のシナリオ）を持つ。自分の代替キーを参照する外部キー 7 本の表 anchors と anchor_codes（own-key-* のシナリオ）を持つ。一緒に取るナビゲーションのクエリ 4 本（named-query-include-* のシナリオ）と、省略できるパラメータのクエリ ListOptional と、OR 群の選択肢に省略できるパラメータを持つクエリ ListAnyOf（named-query-optional-* のシナリオ）と、集約をまとめて読む印（IncludeGraph）のクエリ 3 本＝顧客の FindWithGraph・ListWithGraphAndNotes（注文とメモの Include を重ねる）と注文の FindWithGraphAndCustomer（顧客の親参照の Include を重ねる）（named-query-include-graph-* のシナリオ）を持つ。OpenAPI の変換も出す。本体＋BackendParityFixture.RemoteServer.g.cs＋BackendParityFixture.OpenApi.g.cs の 3 ファイル構成（BackendParity*RuntimeTests。実装先 Remote は通信を説明書と照らす）
- BackendParityEfCoreOnlyFixture：同じ図の EF Core＋リモートだけ（EF Core 単独のスコープ）。本体＋BackendParityEfCoreOnlyFixture.RemoteServer.g.cs の 2 ファイル構成（実装先 RemoteEfCoreOnly のサーバー）
- BackendParitySqlServerFixture.g.cs：BackendParityFixture の図に SQL Server の精度を持つ列の表 value_probes（datetime2(2)・time(2)・datetimeoffset(2)・date・varchar・nchar・varbinary(16)・除外 blob ほか）を足した派生図の SQL Server 方言＋EF Core（値オブジェクトなし。DDL は SET DEFAULT の外部キーを NO ACTION にした `BuildForSqlServerDdl` の図から作る。BackendParitySqlServerValueRuntimeTests）

## 同じコマンドで書き直すもの

- 同じコマンドで、ランタイムパッケージ用ソース 7 本（`src/QuickER.Runtime*/Runtime*.g.cs`・RuntimePackageSourceDriftTests）、動くサンプルのチェックイン生成物（ec-order の `EcOrder.g.cs` / `EcOrder.g.md` / `EcOrder.sql`、ec-order-remote の `EcOrderRemote.g.cs` / `EcOrderRemote.RemoteServer.g.cs` / `EcOrderRemote.OpenApi.g.cs` / `EcOrderRemote.sql`・EcOrderSampleDriftTests / EcOrderRemoteSampleDriftTests＝実 `quicker generate`・`quicker ddl` と同一経路で照合し、DDL は BOM・改行までバイトで比べる）、公開 API の承認ファイル（`tests/QuickER.Tests/PublicApi/`）も再生成される。いずれも .gitattributes で eol=crlf 固定。OpenAPI の説明書の承認ファイル（`*.openapi.json`・OpenApiDocumentDriftTests）も同じ変数で書き直される（eol=lf）
- テストのエンジンの種の指紋の記録 2 本（`tests/QuickER.Tests/TestSupport/engine-fingerprints.json`／`tests/QuickER.Tests.Integration/engine-fingerprints.json`・eol=lf）も同じ変数で書き直される（Integration の分は同じコマンドを `tests/QuickER.Tests.Integration/QuickER.Tests.Integration.csproj` に向ける。各アセンブリの EngineFingerprintDriftTests が検証）。指紋は生成器の乱数の引き方の変化を検出するもので、実行の列は守らない（→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`）
- 影響の地図（`tests/QuickER.Tests/TestSupport/impact-map.md`・eol=lf・ImpactMapDriftTests）も同じ変数で書き直される。Integration の台帳を変えたときは、先に Integration の写し（`tests/QuickER.Tests.Integration/protection-registry.json`・ProtectionSnapshotDriftTests）を書き直す（同じコマンドを `tests/QuickER.Tests.Integration/QuickER.Tests.Integration.csproj` に向ける）。地図はほかの区切りのマージで台帳・規則が変わると変わるので、マージの後に書き直してそろえる（→ `tests/QuickER.Tests/TestSupport/CLAUDE.md`「影響の地図」）
- 機能 × 実装先の行列（`tests/QuickER.Tests.Integration/GeneratedRuntime/runtime-matrix.md`・eol=lf・`RuntimeTestMatrixTests.RuntimeMatrixDrift_MatchesRecord`）も同じ変数で書き直される（同じコマンドを `tests/QuickER.Tests.Integration/QuickER.Tests.Integration.csproj` に向ける）。テストのクラスの属性・行の表・エンジンの登録を変えたら書き直す
