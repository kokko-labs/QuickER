# TestSupport の詳細：値のプール・次元表と網羅・作らない形の宣言

索引は `tests/QuickER.Tests/TestSupport/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## 値のプール（ValuePools/）

- 置き場所は `tests/QuickER.Tests/TestSupport/ValuePools/`（名前空間 `QuickER.Tests.TestSupport.ValuePools`）。BCL だけに依存し、Integration が `Compile Include="..\QuickER.Tests\TestSupport\ValuePools\**\*.cs"` の glob で同じファイルをコンパイルする（Engines と同じ向き）。
- 形：型ごとの静的なクラス（`DateTimePool`・`IntegerPool`・`DecimalPool`・`NarrowingPool`・`BooleanPool`）が、名前つきの値 `PoolValue<T>(Name, Value, Why)` の並びを返す。名前は生成の表の値のプールの水準の名前にそのまま使う。
  - `DateTimePool.Around(基準の日)`：0 時ちょうど・時刻つき・翌日の 1 tick 前・datetime の読み戻しの間（基準の日に依る）と、datetime の範囲の外の 2 つ（基準の日に依らない）。値のプールの正本の区切りで、datetime の刻みで決まる値（`LegacyNames`＝読み戻す値 .003・読み戻す値と刻みの間の窓 2 つ・刻みの外の帯 2 つ）と smalldatetime の分と範囲で決まる値（`SmallNames`＝29.998 秒・29.999 秒・範囲の端ちょうど 2 つ・範囲の最後 +30 秒・最初 -1 秒）を末尾に足した。Kind はどれも Unspecified で、付け替えは `WithKind`。
  - `IntegerPool.Around(当たる値, 列の型の上限)`・`DecimalPool.Around(当たる値, スケール)`・`DecimalPool.BeyondLong`・`DecimalPool.IntegralDecimalOf`：列の行に当たる値・小数の値・列の型の外の値・整数の値の decimal。`DecimalPool.Around` は 0・負の値・スケールちょうどの最小の単位・0.999 も末尾に持つ。名前つきの値 1 つずつ：`DecimalPool.BeyondPrecisionOf`（精度の外）・`BelowLong`（long の下限の 1 つ下）・`BeyondDoubleFractionValue`（2^53 を超える整数の間の小数）・`NearLongMaxFractionValue`（long の上限の近くの小数）、`IntegerPool.TypeMinOf`・`BelowTypeMinOf`（型の最小とその 1 つ下）・`SignBoundaryOf`・`UnsignedMaxOf`（符号だけの変換の変換先の型の最上位ビットと最大）。
  - `NarrowingPool.Around(当たる値, 範囲の外の値)`：値を変える明示の変換（縮める数値の変換・小数から整数）の元の値。変換で値が変わらない値（対照）・小数部が落ちる値・変換先の型の範囲の外の値。値の側の変換では変換する値、列の側の変換では変換される行の値の例で、比べる値はその値を同じ変換に通した値。
  - `BooleanPool.Values`：真と偽（NULL 許容の bool の列の行に当たる値。区切り a のフェーズ 4 の XT5）。
- 使うのは値の束縛の生成の表（`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「値の束縛の生成の表」）。手書きの述語の表の重なる行は、値のプールの正本の区切りで、プールの水準で表す生成の表の必ず含む行へ移した（表せない形の行と値は述語の表に残る）。プールの値の分類は `ValuePoolTests` の表（Around の値と名前つきの値の行）が固定する。
- 値の端の正本：値の端（水準）の一覧は `ValueEdges.All`（`ValueEdge`＝Id・系統 `ValueFamily`・製品の分岐・列の相が要るか）で、値と列の相（`ValueColumn.FromSqlType`＝長さ・精度・スケール・刻み・範囲）から当たる端を返す判定 `ValueEdges.Classify` の 1 か所が決める。端ごとの代表の値は `ValueEdgeSamples.For`、端の境目の値は `DateTimeEdges`・`NumericEdges`・`TextEdges` の名前つきの定数（タブ・全角の空白・全角の英数字はエスケープで書く）。
  - 自己検査：`ValuePoolTests.Roster_IsWellFormed`（Id の一意・系統）・`ValuePoolTests.Samples_HitTheirEdge`（代表の値がその端に当たる）・`ValuePoolTests.Boundaries_CoverEveryEdgeBothWays`（どの端にも当たる値と当たらない値の境目がある）・`ValuePoolTests.PoolValue_IsClassifiedAsExpected`（プールの値の分類の表）。
- 値を受ける水準の行列：両アセンブリのエンジンの台帳の全部の部分と単体の表の台帳の全部の表が、`ValuePoolUseDeclarations` に、値を受ける（受ける系統と受けない水準の行 `ValueEdgeNotDrawn`＝作らない形の宣言と同じ Accepted / Pending）・受けない（理由）・後で棚卸しする（理由と区切り。今は双方向同期のモデルの部分と同期の表）のどれかを持つ。受ける部分は、エンジンの入力（行・単位・生成器が作る値）を観測する関数（`*ValueObservations.cs`＝DB を使わない）で当たった端を集め（`ValuePoolObservedMatrix`）、宣言と 2 方向に照合する（受ける系統の端は、観測されるか受けない行にあるかのちょうど一方。受けない行の端が観測されたら行を消す）。
  - ガード：`ValuePoolUseTests`（`Declarations_AreWellFormed`・`Declarations_CoverEveryRegisteredPartOnce`・`Guards_ReferToExistingProtections`・`ValueReceivingParts_AreObservedSomewhere`・`ObservedPart_MatchesDeclaration`）・`ValuePoolUseIntegrationTests`（`Parts_MatchDeclaredList`・`ObservedPart_MatchesDeclaration`＝Integration で観測する部分）。
  - 水準を足したら観測される端が増えるので、受けない行から外す（全部外れたら行を消す）。エンジンの部分・表を足したら、宣言に 1 行足すまで赤になる。
- 値の端を直に書かない：値を受ける部分のテストのソースは、値の端の値をプールから引き、直に書かない（`rule:value-edge-literal-copies`。見つける形は `Guards/Finders/ValueEdgeLiterals` の 7 つ＝日時の範囲の端・1 tick の端・datetime の刻み・TimeSpan の端・浮動小数点の端・2^24・2^53 の端・ASCII の外の文字を含む短い文字列）。範囲は宣言の受ける部分のテストのソースから作り（`SourceScope.FromDeclarations`）、正本の代表の値 `ValueEdgeSamples.cs` を見つける形の証人にする（拾えなくなったら件数が合わずに赤）。直に残すのは理由つきの既知の一覧（`SourceRules.ValueEdgeKnown.cs`）だけ。Kind と型の端（`MaxValue` / `MinValue`）は BCL の定数が正本なので拾わず、エンジンに届いているかは行列の観測が見る。

## 次元表と網羅

エンジンは「何の次元を、どの水準まで流しているか」を宣言として持つ。同じ `Engines/` に置く。

- 部品は 7 つ。
  - `DimensionTable`：`Factor` / `Level`、それが製品のどの軸の項目かを示す `AxisMember`（`Level.Source`〔列挙値〕・`Factor.Source`〔プロパティ〕）、3 条件で網羅する `FactorGroup`、組み合わせられない組の `isValid`、`RequiredPairs` / `RequiredTriples`（`fixedLevels` でその実行で固定した因子を扱う）。
    - `isValid` は部分の割り当てを受け、**原理的に起こり得ない組だけ**を規則ごとに理由のコメントつきで書く。エンジンがまだ出していないだけの組は書かない（書くと、埋めるべき穴が目録から消える）。
  - `CoveringArray.Generate(table, seed)`：2 条件と指定の組の 3 条件を網羅する行を決定的な貪欲法で作る。行き詰まれば総当たり（上限 `MaxExhaustiveTrials`）で探し、無ければ組を名指しして断る。使うのは同期計画の形の行（`SyncPlanShapeRows`）と生成の構成のエンジンの網羅の配列（`CodegenConfigDimensions`）。
  - `CoverageCounter` / `CoverageReport`：1 ケースで決まった水準を `Observe` で数える（スレッドセーフ）。
    - 宣言に無い水準・因子の欠け・`isValid` 違反・固定と食い違う値は `CoverageDeclarationException`。最初の 1 件を覚えて `Report()` が投げ直すので、並列の種の例外に紛れても宣言の誤りとして赤になり、既知の失敗の照合に混ざらない。
    - 網羅すべき組は構築時に因子の組ごとの索引（水準の番号の直積を平らにした配列）へ入れ、`Observe` は宣言の検査を通った割り当ての水準の番号から当たる組を直接引く。全部なめて `IsContainedIn` で数えるのと同じ結果であることを `CoverageCounterTests.IndexedCounting_MatchesNaiveScan`（乱数の次元表・3 因子の集まり・`isValid`・固定・宣言の誤りを含む列で、素朴な数え方と `Report` の全部の値を比べる）が固定する。
    - `WriteSummary` / `WriteGapUsage` が因子 × 水準の回数と一覧の当たり方を出力へ書く。
  - 網羅しない組の一覧：`CoverageGap.Tuple` / `Matching` は Pending（直す区切りと理由が必須）、`AcceptedTuple` / `AcceptedMatching` は Accepted（理由が必須）。
    - Accepted は**製品・プロバイダ・ツールのスキーマの事実でエンジンを直しても埋まらない欠けだけ**。述語は 1 つの因子の組の中だけに当たる。
    - 照合は `CoverageReport.AssertGaps(CoverageGapSet, scope, SeedPlan?)` が `KnownFailureSet` の規則のまま行う。一覧に無い欠けも、一覧にあるのに網羅した組も赤。照合は既定の種の数で流したときだけ。一覧の項目が次元表の組を指していないことは、種の数に依らず宣言の誤りにする。
  - `EngineIds`（13 の ID）と `EngineDescriptor`（ID・部分・次元表・シナリオの数・ソース・守る src の領域）と、アセンブリごとの登録簿。
    - 登録簿は `tests/QuickER.Tests/TestSupport/EngineRegistry.cs` と `tests/QuickER.Tests.Integration/EngineRegistry.cs` の 2 つで、どのエンジンのどの部分があるかの正本。部分はここに列挙しない（部分を足すたびに古くなり、照合するテストも無い）。部分の一覧と各部分のテストのソースは、登録簿から作る影響の地図（`impact-map.md`）の「守りの一覧」で見る。
    - Guard は QuickER.Tests の台帳に載せる（Integration にはガードが無い）。
  - 因子の棚卸し：`FactorInventoryGuard` は、製品の仕様の軸の全項目が、そのアセンブリの登録簿の次元表の Source に載っているか、理由つきの除外（担当のエンジン ID・区切り・空や仮置きでない理由）の**ちょうど一方**であることを検査する。
    14 の軸（設計 2.9 の 13 軸と P3-8 の `ExportOmissionKind`）をどちらのアセンブリが見るかは `FactorInventoryAssignment` が決め、各ガードは自分の軸の並びが割り当てと一致することを表明する。
  - 行列の軸：`MatrixAxis<TAdapter>` は、正本の値ごとにアダプタがちょうど 1 つあるか、理由つきで外してあるかを構築時に検査する。`[MatrixAxisValue]` と `MatrixAxisGuard.DerivedClassesCover`（基底か目印のインターフェースの具象の派生と正本の照合）、`DeclaredValuesMatch`（派生の名乗る値と実際の値の照合）で固める。
    値ごとの違いはアダプタの抽象メンバーにし、アダプタの中で値を名指しして分岐しない。
- 各エンジンの次元表・一覧・記述は、エンジンの隣の `*Dimensions.cs` に置く（例：`SyncModelDimensions`）。どのファイルがあるかは、登録簿が並べる `*.Descriptor` から辿る（ここには列挙しない。決まった形の行の表のように `*Dimensions` の名前でない記述もある）。
- 乱数で操作の列を作るエンジン（同期のモデル・同期計画・実装先の一致）の `Observe` は、生成器が返し終えた値と、コンストラクタで決まる公開プロパティだけを読む（乱数を引かない・生成器の中に置かない。種の指紋が守る）。
- 行列の軸として登録したもの：同期計画の総当たりと名前の DDL の往復の方言の派生 5 つずつ（正本 `DialectNames.All`）・同期のモデルの転送経路（正本 `SyncModelTransport`・目印 `ISyncModelTransportTests`）・実装先の一致（`BackendParityAxis`＝`ParityScenario.Backends` の並びの出どころ）・簡易 DSL の実装先（`DslFuzzBackends.Names` と構成ごとの軸）・方言の型の表のアダプタ 5 つ（`DialectTypeAxis`・正本 `DialectNames.All`）と実 DB の段の方言の派生 5 つ（`DialectTypeRealDbTestsBase`・正本 `DialectNames.All`）・方言の識別子と DDL の表のアダプタ 5 つ（`DialectDdlAxis`・正本 `DialectNames.All`）・形式の往復のアダプタ 5 つ（`FormatAxis`・正本は製品の `DiagramExportFormat` ＋ C# リバース。画像・SQL・スキーマ JSON は理由つきの除外）と形の行の形式の派生 5 つ（`FormatShapeTestsBase`・同じ正本）・チャットエンジンのアダプタ 4 つ（`ChatEngineAxis`・正本は製品の `ErChatBackendKind`。除外なし）・API キー接続のドライバのアダプタ 3 つ（`ChatDriverAxis`・正本は QuickER.AI の `IChatTurnDriver` の具象。振り分けるだけの `ProviderRoutingTurnDriver` は理由つきの除外）・機能モジュールの契約のアダプタ 4 つ（`FeatureModuleAxis.Axis`・正本は製品の `FeatureModuleCatalog.CreateModules()` の Id。除外なし。モジュールごとの違い〔解決できるサービス・ツールバーの並び・終了失敗の記録先の要否・ホストのイベントへの追従〕はアダプタの宣言。`FeatureModuleContractTests.Axis_CoversCatalog` が正本との一致を固定）・モックプロジェクト生成の実行器のアダプタ 4 つ（`MockAgentAxis`・正本は QuickER.AI.Mock の `IMockProjectAgent` の具象の型の名前。除外なし。`MockAgentContractTests.Axis_CoversAuthoritativeValues` が固定）・生成コードのランタイムのテストの実装先（`RuntimeTarget`・`TestSupport/RuntimeTargets.cs`。正本は製品の `CodeGenerationOptions.SupportedRepositoryDialects` と `DialectNames.All`。派生でなくテストのクラスの属性 `RuntimeCellAttribute` で名乗り、機能 × 実装先の行列を作る＝`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「機能 × 実装先の行列」）。
- 方言の DDL の表（`DialectDdlRows`）は、DDL・同期スクリプトの出力をテスト側の読み取り器（`DialectDdlReader`＝アダプタの区切り文字で識別子を読み戻し、製品のクォートの関数を使わない）で構造の行へ写して照合する。全行に 3 つの照合を自動で掛ける：書式のカルチャで出力が変わらないこと（DDL は生成の日時を持たないので、何も伏せずに比べる）・入力に CJK が無ければ出力に CJK が無いこと・`Treats` を書いた行は手で書いた扱いが `UnsupportedTreatments` と一致すること（扱いの表はすべてのマスを持つので、台帳に登録の無い行も照合される）。網羅の照合（`DialectDdlTableTests.Coverage_MatchesDeclaredGaps`）は、行が宣言した観点に加えて、自動の照合が実際に走った観点（カルチャ・英語）も数える。数えるのは照合の経路（`DialectDdlRunner.Check` の `autoCheckRan` の通知）で、英語の照合は入力に CJK が無いときだけ走る。照合の呼び出しを外せばその組が欠けに戻って赤になる（全行に掛かる「はず」で数えない）ので、網羅の照合は行を実際に流す。ガード：`DialectDdlTableTests`。
- 方言の型の表（`DialectTypeRows`）の網羅は、宣言のセル（`DialectTypeRows.Matrix.cs` の `MatrixCells`＝全正規型 × 5 方言の書き出しの表記と読み戻しの種類・再書き出しの表記・取込の表記）から期待を導く生成の行（`matrix-<観点>-*`）が持つ。行は手で書かず、観点ごとの生成関数（`DialectTypeRows.Matrix{Text,Canonical,Derived}.cs`）が作る。表記を入力にする観点は（方言, 表記）ごとの行、正規型・型トークンを入力にする観点と方言切替は 1 行を 5 方言で流す。解析できない表記・読めない引数は、解析の行（期待 `fail`）の入力から導く（一覧を 2 回書かない）。
  - 宣言のセルから期待を導く行は、製品が宣言どおりに動くかを確かめるだけで、宣言そのものの誤りは捕まえない（同語反復になる面がある）。宣言の正しさは docs の方言の表の照合（`DialectDocsTableTests`）と実 DB の段（`DialectTypeRealDbTestsBase`）が受け持つ。マッパーの行の「種類 → C# の型」の表（`ClrTypeOf`）は 5 方言の独立した実装を同じ表へ突き合わせるので、同語反復にならない。
  - 網羅しない組は受け入れ 1 組だけ（取込の表記 × 読めない引数：取込の入力は DB のカタログの値で、読めない引数を作る入力ではない）。ガード：`DialectTypeTableTests`（`Coverage_MatchesDeclaredGaps`・`ParsedKinds_MatchCatalog`）。
  名乗りの照合は Docker が無くても流れる（ガードの Fact はコレクションにもスキップにも入れない）。
- 運用：
  1. 一覧に載っている組が出るようになったら赤になるので、その項目を一覧から消す。除外も同じ（次元表に載った項目は除外から消す）。
  2. 乱数のエンジンの一覧は、既定の種の決まった列での網羅に合わせて書いてある。種の指紋が変わったら（生成器を変えたら）、指紋と一緒に一覧も書き直す。
  3. 列挙を全数で流すエンジン（水準もテストのループも同じ `Enum.GetValues` から作る）では、列挙に足した値は自動で水準になって実際に流れるので棚卸しは緑のまま。その値の組が出たかは網羅の計数が見る。水準を全数から作ってよいのは、ループや生成器の選び方も同じ列挙から作るときに限る。
  4. 網羅しない組を埋める行の期待は、製品の XmlDoc・CLAUDE.md から導く。文書に定めが無く今の振る舞いを写すだけの行は、行の説明の先頭に「特性の固定（文書に定めが無い今の振る舞い）：」と書き、根拠の実装のファイル:行をコメントに添える（文書に定めができたら書き直す。方針を黙って決めてしまう振る舞いは特性として固定せず、理由つきで残す）。
- 表の領域を述語で定義するとき（例：生成が通る構成だけを網羅する表）は、述語を正本の規則（テスト側の予測の規則）から参照し、領域の外の組を別の表で網羅する。isValid の原則（原理的に起こり得ない組だけ）とは別の仕組みで、isValid の意味は変えない。
  - 例：生成の構成のエンジン（CodegenConfig）は、全組を網羅して診断の予測を照合する Errors の表と、生成が通る構成だけを網羅してコンパイル・意味・探針・関係を数える Success の表に分ける。Success の領域の述語（`CodegenSuccessDomain`）は診断の規則（`DiagnosticRules`）のエラーの規則を参照する。ガード：`CodegenSuccessMatrixTests.Coverage_MatchesGaps`・`CodegenSuccessMatrixTests.DomainPredicate_ReadsOnlyRuleFactors`。
    - 図の形のキー（`Key`）は 6 水準：int・composite・string・int-nullable（NULL 許容の印のある主キー）・composite-only（どの表も複合主キー）・keyless-only（どの表も主キーなし）。後の 2 つは Repository を作れる表が無い図で、同期の「対象の表が 1 つ以上」のエラーがキーの形を読むので、領域の述語が読む因子（`CodegenSuccessDomain.RuleFactors`）に `Key` を含む。int-nullable の行には関係 PrimaryKeyNotNull を掛ける。
  - 生成の構成のエンジンの決まった行（`CodegenCases*.cs`・`CodegenCaseTests`）は、生成テキストの部分文字列・正規表現・行で判定しない。判定の部品は `CodegenConfig/Judges/` にある：宣言（`CodeRule`＝型・メンバーのシグネチャ・属性と引数・using の集合・意味モデルの参照と呼び出しと引数・`new` 式・Fluent の鎖・XmlDoc の入力由来の文・2 つのメソッドの本体の構文の等価 `SameBody`）・参照を絞ったコンパイル（`ReducedReferences`）・EF Core のモデル（`EfCoreModelFact`）・実行の探針（`ExecCheck`・`ProbeKit`。SQLite の実行は `ProbeKit.WithSqlite`）・製品の解析器を通す判定（`ParsedCheck`）・API リファレンスの Markdown の構文木（`MarkdownRule`）・2 つの生成物の関係（`Relations`）。
    - 全行に掛かる診断の文の性質（どの診断の文にも対になっていないサロゲートが無い）は `CodegenRunner.LoneSurrogateProblems` が診断の段で見る。
    - 主キーの列に NULL 許容の印がある図を持つのは、関係 PrimaryKeyNotNull を掛けた行だけ（`Column.IsNullable` の既定は true なので、書き忘れた図が生成の入口の読み替えの経路を黙って通る）。ガード：`CodegenCaseTests.NullablePrimaryKeyDiagrams_AreOnlyInPrimaryKeyNotNullRows`。
    - 簡易 DSL の条件の訳し方は P3-6 で総当たりへ寄せた：意味は `DslConditionFuzzTests`、エミッタの綴りは `QueryConditionCSharpEmitterTests` の表（エミッタの直接の出力）、動作に出ない形の表明だけを元のメソッドに「残す理由（P3-6）：…」で残す。
    - 構造で言えない表明（式本体・SQL Server の SQL の断片・例外の文言・生成器の固定の英文・書式・簡易 DSL の条件の訳し方）は、元のテストのメソッドに文のまま残し、メソッドの前に「残す理由（P3-4b）：…」のコメントで理由と移した先の行を書く。重なる先へ任せて消すのは、同じ入力・同じか強い期待で見ている先だけ（チェックイン済みのフィクスチャで動く Integration のテストは、テンプレートを壊しても再生成するまで赤にならないので重なる先にしない）。
- ガード：TestSupport 直下の `DimensionTableTests` / `CoveringArrayTests` / `CoverageCounterTests` / `ScenarioTableTests` / `MatrixAxisTests` / `EngineRegistryChecksTests` / `FactorInventoryTests`、両アセンブリの `EngineRegistryTests` / `FactorInventoryGuardTests` / `MatrixAxisGuardTests`。mutation 実証済み（理由つきで外した値は緑のまま）。

### 作らない形の宣言

乱数・総当たりの生成器が、製品は分岐するのに作らない形を、理由つきで宣言して機械で守る。

- 使い分け：
  - `isValid`：原理的に起こり得ない因子の組。
  - 網羅しない組の一覧（`CoverageGap`）：因子で表せる組のうち、観測しなかったもの。
  - 作らない形の宣言：因子より細かい形（値の幅・手の組み合わせ・図の形など）で、生成器が作らないもの。生成器の XmlDoc に「作らない」の散文の一覧を書かず、宣言を指す 1 文にする。
- 型は `Engines/NotGenerated.cs`。
  - `NotGeneratedDeclaration`：生成器 1 つの宣言（生成器の名前・入力を受け取るエンジンの部分・作らない形・作らない形が無いときの理由）。
  - `NotGeneratedShape`：1 行（Id・形・種類・直す区切り・理由・受け持つ守り）。作る入口は `NotGenerated.Accepted` / `NotGenerated.Pending`。
  - 種類は既知の失敗と同じ `KnownKind`。Accepted は製品・DB・docs の事実で作らない形、Pending は水準を足す区切りがある形。Pending は直す区切りを持ち、Accepted は持たない（判定は `KnownFailureSet.KindProblem` を共有）。理由は因子の棚卸しと同じ `FactorInventoryGuard.IsVagueReason` で断る。
  - 受け持つ守りは CLAUDE.md の「ガード：」と同じ書き方（地図の名前・テストのクラスとメソッド・名前に続けた行 Id）。どこでも見ていない形は印 `NotGenerated.Unguarded` を書く。印の無い空は赤。
- 機能 × 実装先の行列との関係：宣言は `Matrix` を既定値なしで持つ。`NotGeneratedMatrix.Runtime`（生成器の入力が行列の担当のセルへ渡る）か、`NotGeneratedMatrix.Outside(理由)`（同期計画・名前・GUI・生成の構成など行列の外のエンジン）のどちらか。
  - Runtime の宣言の形は、守りを外すセル（`InCells(機能, 実装先…)`＝機能の名前と `RuntimeTarget` の名前）か、セルを外さない理由（`WithoutCell(理由)`＝docs の契約の外の形・原理的に起こらない形・セルの担当の中で守りを外さない形）のちょうど一方を持つ。Outside の宣言の形はセルを持たない。外したセルは行列の生成物に「担当（作らない形 n）」（Pending があれば「担当（作らない形 n・Pending m）」）と出る（`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「機能 × 実装先の行列」）。
  - 方針（`NotGeneratedPolicies`）で作らない形は `UnderPolicy(方針)` を付け、方針の区切りの Pending にする（方針を持つことと、方針の区切りの Pending であることは同値）。方針は Id・名前・区切り・根拠を持ち、行列の生成物の「方針で作らない形」の節が、方針ごとに形と、同じ区切りの分岐の軸の台帳の Pending を並べる。
  - 今の方針は「QuickER 版を先にする」（`quicker-first`）の 1 つ。QuickER 版（ADO・インメモリ・リモート）の空き・不具合・改善を先にし、EF Core 版だけの空きはきっかけ待ちにする。区切りは「きっかけ待ち（EF Core だけの空き）」で、台帳の `BranchAxisLedgerEntries.EfCoreTriggerSlice` も同じ値を使う（写しを置かない）。
  - 分岐の軸の台帳が理由に名指す作らない形（`LevelReason` の `NotGeneratedId`＝`生成器/Id`）は宣言に実在する（`BranchAxisLedgerChecks.NotGeneratedIdProblems`。軸の水準の作らない理由・項目の入れない水準・宣言の点検の Pending・照らす範囲に入れない名前の全部を見る。並べ方は `BranchAxisLedgerChecks.NamedReasons` の 1 か所で、行列の方針の節と共有する）。
- 台帳の領域：宣言は、分岐の軸の台帳の領域（`Area`＝`BranchAxisLedgerEntries.Areas` の Id）と、領域を持たない理由（`NoAreaReason`）のちょうど一方を持つ（`NotGeneratedGuard.CheckArea`）。領域を持つ宣言の形は、範囲を書けばその領域の範囲の全体で照合する（「根拠の範囲」）。領域を持たない宣言の形は範囲を持てない。今は簡易 DSL と値の束縛の生成の表が `value-binding`・同期のモデルが `sync-engine`・同期計画が `sync-plan` で、ほかは理由を書く。
- 置き場所：生成器の隣の `{生成器}NotGenerated.cs` の `internal static class {生成器}NotGenerated` に、静的なプロパティ `Declaration` で置く。既存の `*Dimensions.cs` には置かない。
  - 今の宣言：Integration の `SyncPlanFuzzNotGenerated`（同期計画の総当たりと能力の組の網）・`SyncModelNotGenerated`・`BackendParityNotGenerated`・`BackendParitySqlServerSaveNotGenerated`・`BackendParitySqlServerValueNotGenerated`・`BackendParityHookAssignedKeysNotGenerated`（Before のフックが新しい行のキーを決める保存の軸のシナリオ）・`TranslatorParityBindingRowsNotGenerated`（値の束縛の生成の表）・`NameFuzzDdlRoundTripNotGenerated`、QuickER.Tests の `DslFuzzNotGenerated`（SQLite・MySQL と SQL Server）・`NameFuzzNotGenerated`・`CanvasInputNotGenerated`・`DocumentFileNotGenerated`・`ToolArgumentShapeFuzzNotGenerated`（網羅型）・`CodegenConfigNotGenerated`（網羅の配列の行の番号を種にするだけなので空の宣言）。
  - Pending の直す区切りは、決まっている区切りの名前か「（未起動）」を添えた区切りの仮の名前を書く。区切りの一覧では照合しない（区切りは増えるので）。
  - **宣言のファイルは Engines の型と BCL だけを参照する純粋なデータにする。** Integration の宣言は QuickER.Tests へ逆向きに Compile のリンクで入る（QuickER.Tests の csproj の `..\QuickER.Tests.Integration\**\*NotGenerated.cs`）。Integration の型を参照すると QuickER.Tests のビルドが止まる。リンクの向きはほかの共有（QuickER.Tests の実体を Integration がリンクする）と逆で、受け持つ守りの照合の関数と影響の地図が QuickER.Tests にしか無いため。
  - QuickER.Tests の宣言のうち Integration も使う生成器のもの（`DslFuzzNotGenerated.cs`・`NameFuzzNotGenerated.cs`）は、既存の `DslFuzz*.cs`・`NameFuzz*.cs` のリンクで Integration にも入る。
  - 宣言のファイルは CLAUDE.md の照合の行 Id の本文から名前で外す（`tests/QuickER.Tests/Docs/CLAUDE.md`「CLAUDE.md の照合」）。宣言に書いた行 Id が宣言そのものに当たって実在に見えないようにするため。
- 照合：
  - 宣言はアセンブリから反射で集める（`NotGeneratedGuard.InAssembly`）。一覧を手で持たない。
  - 種を使うエンジンの部分（台帳のテストのソースの本文に `SeedSource.Resolve(` があるもの）は、どれかの宣言の部分に載る。網羅型の生成器（種を使わない）も宣言を置いてよく、置いた宣言は同じ規則で照合する。
  - 宣言のエンジンの部分は影響の地図の守り（両アセンブリの台帳）に実在する。宣言を持つ型は `{生成器}NotGenerated.cs` にだけある。
  - tests/ のすべての宣言のファイルの宣言が QuickER.Tests に入っている（逆向きのリンクが外れると、Integration の宣言が黙って照合の外に出るため）。宣言のファイルは CLAUDE.md の照合の行 Id の本文に入っていない。
  - 受け持つ守りは、CLAUDE.md の照合と同じ関数（`ClaudeMdReferenceTests` の `ReferencesIn`・`FindMissingTestNames`・`FindMissingMapNames`・`FindForeignRowIds`・`FindMissingRowIds`）で読む。地図の名前かテストの名前を 1 つ以上持ち、バッククォートの語はどれも名前か行 Id として読め、名前に続けた行 Id はその持ち主のソースにある。
- 運用：水準を足して作るようになった形は、宣言の行を消す。宣言に無い「作らない」を見つけたら行を足す。
- ガード：QuickER.Tests の `NotGeneratedGuardTests`（構造・網羅・部分の実在・宣言のファイル・受け持つ守り）と Integration の `NotGeneratedGuardTests`（構造・網羅）。構造の照合は、行列との関係の欠け・Outside の理由の空と曖昧・Outside の形のセル・Runtime の形のセルと理由の両方か無し・空か重複したセル・知らない方針・方針と方針の区切りの Pending の食い違いも名指す。台帳の名指す作らない形の実在は `BranchAxisLedgerGuardTests.NotGeneratedIds_Exist`、行列のセルの照合は `RuntimeTestMatrixTests.EveryMatrixCell_ShouldBeCoveredOrDeclaredAsGap`。自己検査は `NotGeneratedTests`（壊した宣言・架空の名前と行 Id・宣言の無い種を使う部分・印の無い空の守り・行列との関係と方針の壊し方を名指しし、整った宣言と印つきの空を通す）と `BranchAxisLedgerChecksTests.NotGeneratedIds_ReportMissingDeclarations`。
