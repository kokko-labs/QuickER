# TestSupport（tests/QuickER.Tests/TestSupport）

テストの土台（エンジンの共通の枠組み・共有の部品・横断のガード）の規則を置く。
`QuickER.Tests` と `QuickER.Tests.Integration` の両方が使う部品は、WPF に依存しないものだけを Compile のリンクで共有する。
共有の向きは、生成フィクスチャと同じく QuickER.Tests の実体を Integration がリンクする向き。逆向き（Integration の実体を QuickER.Tests がリンクする）は、生成器の作らない形の宣言だけ（「作らない形の宣言」）。
同期計画の総当たりの規則（表明 1b・1 種の例外の記録など）は `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「総当たりの表明と運用」を、名前の総当たり（NameFuzz）は `src/QuickER.Model/CLAUDE.md`「名前の総当たり」を参照する。

## エンジンの核（Engines/）

- 置き場所は `tests/QuickER.Tests/TestSupport/Engines/`（名前空間 `QuickER.Tests.TestSupport.Engines`）。
  BCL と xUnit だけに依存する。Integration が `Compile Include="..\QuickER.Tests\TestSupport\Engines\**\*.cs"` の glob で同じファイルをコンパイルするので、WPF に依存すると Integration のビルドが止まる。
- 部品は 7 つ。
  - `SeedSource` / `SeedSettings` / `SeedPlan`：種の数の環境変数の解析を 1 つにする。
    - 優先は「単独の種の変数 → 個別の数の変数 → プロファイルの既定」。
    - `int.TryParse(NumberStyles.None, InvariantCulture)` で読み、数が読めない・0 以下なら既定へ倒す。単独の種が読めなければ無視する。どちらも `Warnings` に残す。
    - `QUICKER_ENGINE_PROFILE=nightly` で夜間の既定の数になる（普段の数以上・同じ開始番号から連番＝普段の種を先頭に含む）。
    - `IsDefaultCount` は、数をプロファイルの既定から決めたときだけ真。環境の読み取りは引数で差し替えられる。
  - `KnownFailureSet`：既知の失敗の一覧。
    - `EngineFailure`（範囲・署名・詳細・種・`Source`）と `KnownEntry` で組む。`Source` はエンジンの元の結果で、述語の項目が構造で判定するために持つ（照合と報告は読まない）。
    - `KnownKind` の Pending は `FixedIn`、Accepted は `Reason` が必須。照合は `KnownMatch` の 4 つ。乱数の項目は `RandomSeeds`。
    - 構築時に整合を検査し、`Classify` が「載っていない」「載っているのに起きない」「理由の断片の食い違い」の 3 つを返す。
    - 「起きない」を数えるのは、決定的なシナリオの項目は常に。乱数の項目は `Reproduction`（`KnownReproduction`）が言う既定の種の数で流したときだけ。決定的な項目は `RegularSeeds` だけ。
      - `RegularSeeds`：普段と夜間の既定の種の数で数える（既定）。
      - `NightlySeeds`：夜間の既定の種の数でだけ数える（夜間に見つけた失敗）。
      - `NotGuaranteed`：数えない。
    - 種を持たないエンジンは `Classify(observed, ownsScope)`（受け持つ範囲に乱数の項目があれば断る）を使う。問題の文だけが要るときは `KnownReport.Problem`。
  - `KnownCaseLedger`：ケース ID ごとに検証本体を流し、例外を「範囲＝ケース ID」の失敗にして `KnownFailureSet` へ渡すだけの台帳。照合の規則は持たない。項目は `KnownCaseLedger.Case`（ケース ID・指摘・直す区切り・期待する理由の断片）。
  - `EngineReport`：先頭 8 件（エンジンが指定）を再現の手順つきで詳しく書き、残りは範囲ごとの件数にする。種のある失敗は、残りの種の番号も範囲ごとに小さい順で並べる（`EngineReport.MaxListedSeeds`＝範囲ごとに 50 個まで・超えた分は数だけ）。件数だけだと、詳しく書いた先頭の外の種が読めず、落ちた種の一覧を取り違える。ガード：`EngineReportTests.Render_ListsSeedsOfTruncatedFailures`。
  - `CoverageGuard`：`AtLeast` / `ContainsAll`。黙った空振りを止める。
  - `SeedFingerprint` / `FingerprintFile`：種ごとの生成器の入力の要約の指紋の記録と照合。
    照合は、普段の既定の種の数なら全数・夜間の既定の種の数なら記録にある種の全部・個別の指定なら重なりだけ。書き直しは普段の既定の種の数のときだけ。
  - `SeedSummary`：要約の書き方。値は型名つき・インバリアント、文字列は引用して ASCII 以外を `\uXXXX`、日時は往復の書式（DateTimeOffset は時差なしの時刻と `@` の後の時差＝`2024-01-01T12:00:00.0000000@+09:00`。時刻の直後に時差を書くと時差のガードが機械の時差と見分けられない）、バイト列は 16 進、一覧は要素を展開、オブジェクトは公開プロパティを名前の序数順に展開する。
    Kind が Local の日時は、機械の時差を付けず `DateTime:Local:` と時差なしの時刻を書く。読むだけで乱数を引かない。
- ガード：TestSupport 直下の `SeedSourceTests` / `KnownFailureSetTests` / `KnownCaseLedgerTests` / `EngineReportTests` / `CoverageGuardTests` / `SeedFingerprintTests`。mutation 実証済み。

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

## 既存エンジンの載せ替え

- 既存の 7 エンジン（同期のモデル・同期計画・実装先の一致・簡易 DSL・名前・ツールの引数・Undo）は、核の部品を通す。変数名・既定の種の数・開始番号は変えていない。
- 種の解析は `SeedSource`。各エンジンが `SeedSettings` を持つ（`SyncModelRuntimeTests.Seeds`・`SyncModelSignatures.Seeds`・`SyncPlanFuzzTestsBase.SeedSettingsFor`・`BackendParityRuntimeTests.Seeds`・`NameFuzz.SeedSettings`〔簡易 DSL と共有〕）。
- 既知の失敗は `KnownFailureSet`。一覧を持つクラスの名前は残した。
  - 同期のモデルの一覧：エンジンの端末（決定的なシナリオの Theory と直結の乱数）は `SyncModelKnownFailures.EngineSet`（空）、転送の乱数は `SyncModelEngineTransports.Known`（空）、SQL Server でだけ起きる失敗は `SyncModelEngineTransports.SqlServerOnly`（空）。乱数の項目は決定的な項目の Family（`SyncModelRuntimeTests.Family`）から作る。
  - `SyncPlanFuzzKnownFailures.Set`：範囲は方言。述語は `Source` の `FuzzSeedOutcome` を読む。
  - `BackendParityKnownDifferences.Set`：範囲はシナリオ、署名は「実装先:観点」。受け入れた差は Accepted。
  - `NameFuzzKnownFailures.Set` / `DslFuzzKnownFailures.Set`：観測は `FuzzFailureLog` が集め、項目は `FuzzFailureKey.Known`。
  - `UndoKnownFailures` / `ToolArgumentShapeFuzzKnownFailures` とほかのガードは `KnownCaseLedger`。
- 報告は `EngineReport`、最低件数は `CoverageGuard`（簡易 DSL の 100 件の下限は失敗のキーのまま）。
- 実装先の一致の「受け入れた手の差」は `AcceptedDeviations`（実装先 × 手の種類）。
  - インメモリが外部キーを検査しない差と、NOT NULL を検査しない差が該当する。`DeviatingOp` で印を付けた手から後は、その実装先だけを比べない（打ち切りは `ParityRunResult.Cuts`）。
  - 手を全実装先から作らない理由：作らないと、ほかの実装先を見る機会まで消えるため。
  - 生成器は列の末尾にだけ置く（外部キーの差は `AppendTail`・種の 3 分の 2、NOT NULL の差は値の幅の乱数の列で種の 4 分の 1）。次元表の因子 `Deviation` と、「インメモリ・EF Core・リモート・EF Core 単独のサーバーが比べた手はそれぞれ 9 割以上」の CoverageGuard が黙った減少を止める。
  - 直す区切りのある差は `PendingDeviations`（`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「直す区切りのある手の差」）。
  - 宣言を全実装先へ広げる退行（EF Core・リモートの比較まで黙って打ち切る）は、乱数の種では「打ち切りは宣言の一覧の（実装先・手の種類）にだけ起きる」の表明が、仕組みは `BackendParityRuntimeTests.AcceptedDeviation_CutsOnlyTheDeclaredBackend` が捕まえる。mutation 実証済み。
- 種の解析を 1 つにしたことで変わった挙動（変数を指定しない普段の実行の件数は変わらない）：
  - 同期計画の `QUICKER_SYNC_FUZZ_SEEDS` / `QUICKER_SYNC_FUZZ_SEED` が `int.Parse` の例外にならない（読めない数は既定・読めない単独の種は無視、どちらも警告を出力へ書く）。
  - 実装先の一致の `QUICKER_PARITY_SEEDS` の 0 以下と読めない値が既定になり、解析がインバリアントになる。
  - `QUICKER_FUZZ_SEEDS` の「既定（2）以下の指定は無視」がなくなる（1 なら 1 種だけ流す）。
  - 同期計画の `QUICKER_SYNC_FUZZ_SEEDS=0` が 0 種でなく既定の種の数になる。
  - 同期計画の読めない単独の種が例外でなく無視になる。
- 簡易 DSL の SQL Server（`NamedQueryDslConditionFuzzSqlServerRuntimeTests`）も種の解析を `SeedSource` へ載せた。読めない `QUICKER_FUZZ_SEEDS` は「既定の 1 種・網羅の照合あり」になる。
- 夜間の種の数（`NightlyCount`）は各エンジンの `SeedSettings` の第 3 引数に置く（「夜間の深い実行」参照）。
- 載せ替えで生成器の入力が変わらないことは種の指紋が、流れるケースの数が変わらないことは `-list full -preEnumerateTheories` の照合が示す。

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
- 行列の軸として登録したもの：同期計画の総当たりと名前の DDL の往復の方言の派生 5 つずつ（正本 `DialectNames.All`）・同期のモデルの転送経路（正本 `SyncModelTransport`・目印 `ISyncModelTransportTests`）・実装先の一致（`BackendParityAxis`＝`ParityScenario.Backends` の並びの出どころ）・簡易 DSL の実装先（`DslFuzzBackends.Names` と構成ごとの軸）・方言の型の表のアダプタ 5 つ（`DialectTypeAxis`・正本 `DialectNames.All`）と実 DB の段の方言の派生 5 つ（`DialectTypeRealDbTestsBase`・正本 `DialectNames.All`）・方言の識別子と DDL の表のアダプタ 5 つ（`DialectDdlAxis`・正本 `DialectNames.All`）・形式の往復のアダプタ 5 つ（`FormatAxis`・正本は製品の `DiagramExportFormat` ＋ C# リバース。画像・SQL・スキーマ JSON は理由つきの除外）と形の行の形式の派生 5 つ（`FormatShapeTestsBase`・同じ正本）・チャットエンジンのアダプタ 4 つ（`ChatEngineAxis`・正本は製品の `ErChatBackendKind`。除外なし）・API キー接続のドライバのアダプタ 2 つ（`ChatDriverAxis`・正本は QuickER.AI の `IChatTurnDriver` の具象。振り分けるだけの `ProviderRoutingTurnDriver` は理由つきの除外）・機能モジュールの契約のアダプタ 4 つ（`FeatureModuleAxis.Axis`・正本は製品の `FeatureModuleCatalog.CreateModules()` の Id。除外なし。モジュールごとの違い〔解決できるサービス・ツールバーの並び・終了失敗の記録先の要否・ホストのイベントへの追従〕はアダプタの宣言。`FeatureModuleContractTests.Axis_CoversCatalog` が正本との一致を固定）・モックプロジェクト生成の実行器のアダプタ 4 つ（`MockAgentAxis`・正本は QuickER.AI.Mock の `IMockProjectAgent` の具象の型の名前。除外なし。`MockAgentContractTests.Axis_CoversAuthoritativeValues` が固定）・生成コードのランタイムのテストの実装先（`RuntimeTarget`・`TestSupport/RuntimeTargets.cs`。正本は製品の `CodeGenerationOptions.SupportedRepositoryDialects` と `DialectNames.All`。派生でなくテストのクラスの属性 `RuntimeCellAttribute` で名乗り、機能 × 実装先の行列を作る＝`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「機能 × 実装先の行列」）。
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

### 分岐の軸の台帳と新しい行の札

直し残し（修正が指摘された 1 つの方言・値の形・入口だけに受け入れの行を足し、隣の枝を残す形）を、「行 1 本」でなく「生成の表の入力の水準＋領域の標準の軸への水準つきの答え」で受けさせる。3 回目の効果測定（2026-11-26）で新しい中以上 12 件のうち 6 件が直し残しだった。4 回目（2026-11-28）は 7 件のうち台帳に項目があったのが 1 件だけで、軸の問いの文に書いてあった水準（精度とスケール・値オブジェクトの列）を答えで選び落としていた。そこで軸に水準の一覧を持たせ、交差させる答えはどの水準も「入れる」か「入れない（理由）」のちょうど一方にした。

- 機械で塞ぐのは 2 つの道：札の対象の表に、水準と軸の答えを宣言せずに行だけ足す道と、交差させる軸の水準を答えずに通す道。水準の一覧そのものの不足・札の外の表と単発の Fact・判定役の宣言の読み方の正しさは、指示書とレビュー（隣の腕の mutation・隣の枝だけを探すレビュー・効果測定の「足りなかった軸の水準」の欄）で受ける（「残る道」）。
- 型は `Engines/ScenarioRowBaseline.cs`（札と写し）と `Engines/BranchAxisLedger.cs`（台帳・標準の軸と水準・答え）。

#### 新しい行の札と減るだけの写し

- 札の対象の表の Id を、減るだけの写し（各アセンブリの `row-baseline.json`・eol=lf）と比べる。写しに無い Id は札（`RowTag`）を持つ：台帳の項目の Id（`RowTag.Ledger`。答えだけの項目でもよい）か、種別つきの理由（`RowTag.Reason`。種別は改名・新機能の行・文書の特性の固定、と対照＝`RowTag.Control`）。種別の無い理由（`Unspecified`）・空や具体的でない理由・台帳に無い Id は赤。
  - **写しに無い行の札にレビューの指摘（`ReviewFinding`）は使えない**：指摘の受け入れは台帳の項目を名指しする（低の指摘・台帳の対象外の高・中は答えだけの項目でよい）。写しにある古い行の `ReviewFinding` はそのまま通る。種別を残すのは古い行を読むためで、形の規則（「指摘の番号（記録）：軸を水準で交差させない理由」）は `RowTag.Problems` が古い行にも掛け続ける。自己検査の行は `ScenarioRowBaselineTests` の `new-row-with-review-finding`・`new-row-review-finding-with-round-prefixed-number`（新しい行は形が整っていても赤）と `old-row-with-review-finding-stays`。
  - 対照の札（`RowTag.Control(照らす行, 理由)`）は、照らす行の Id か水準の Id（`ControlOf`）を必須にし、同じ表のほかの Id であることを照合する（自分自身・ほかの表の Id・無い Id は赤。`ControlOf` を持てるのは対照の札だけ）。自己検査の行は `new-row-control-without-control-of`・`new-row-control-of-missing-id`・`new-row-control-of-other-table-id`・`new-row-control-of-itself`・`new-row-control-of-on-other-kind`。
  - 手で書く表は行 Id に札を付ける（`ScenarioRow.Tag`・インターセプターの表の `InterceptRow` の最後の引数・同期のモデルのシナリオの `SyncModelScenario.Tag`）。生成の表は行 Id でなく、因子の水準（`Level.Tag`・写しの Id は `因子=水準`）と必ず含む行（`RequiredRow`・Id は行の名前）に札を付ける。
  - 札の対象の表の一覧は、各アセンブリに 1 か所（Integration の `RowBaselineTables`＝同期の期待の行・決定的な行〔形の行と来歴の行を除く〕・網羅の行の手で書いた行・述語の表・形の行の水準と必ず含む行・同期のエンジンの決まった行・トリガーの記録の表・トリガーの守りの表・同期のモデルの網羅の行・同期のモデルの決定的なシナリオの手で書いたもの〔`SyncModelScenarios.HandWritten`＝割り込みの全積で生成する名前 `SyncModelScenarios.GeneratedInterruptNames` を除く〕、QuickER.Tests の `RowBaselineTables`＝インターセプターの表 2 つと翻訳器の変換の表 `table:TranslatorConversions`）。QuickER.Tests から Integration の表は見えないので 2 つに分ける。
  - 一覧に入れない表と理由は、Integration の一覧の XmlDoc に書く（網羅の行の種の行＝Id が種の番号を含み生成器を変えるたびに選び直す・来歴の行と割り込みの全積の名前＝全積の生成の行で水準を足すと行が増える形・方言の型の実 DB の表＝5 方言で共有する行を基底の 1 つの Fact が回す）。
- 同期の期待の行の新しい行（写しに無い行）は、実方言を 1 つでも持つなら全実方言に流す（網の能力の鍵と、実 DB の段を持てば実 DB の段の方言の両方）。外す方言は札の `Except(方言, 理由)` に書く。実方言を持たない行（合成の能力の鍵だけの網の行）は規則の外。
- 照合は各アセンブリの `RowBaselineDriftTests`。出力に「写しに無い行 N 本（台帳 M・理由 K）」と札の一覧を書く（review-gate が毎回読む）。
- 書き直し（`QUICKER_REGEN_FIXTURES`）は、写しのうち今もある Id だけを書く（消えた Id を落とすだけ）。Id を足さず、写しに無い表も書かない。行を足して書き直しを流しても札の問題は赤のまま。写しから表の項目を消して書き直しても、その表は書き戻されずに赤（`写しに表が無い`）。
  - **表を一覧に足すときは、写しの JSON にその表の項目（今の Id の全部）を手で足す**（差分にそのまま見える）。一覧から外すときは写しの項目も消す（残すと赤）。
  - 写しのファイルが無いときに全部を書く道は無い（消して作り直す抜け道になるため。無ければ全行が札なしで赤）。

#### 分岐の軸の台帳

- 宣言は `tests/QuickER.Tests.Integration/BranchAxisLedgerEntries.cs`（純粋なデータ）。作らない形の宣言と同じく QuickER.Tests へ逆向きにリンクし、CLAUDE.md の照合の行 Id の本文から名前で外す（判定役・指摘のセル・照らす先に行 Id を書くため）。
- 1 項目＝直し残しの指摘 1 つか、軸への答えだけを残す指摘・過去の修正 1 つ：Id・指摘・領域・状態・結び・判定役・標準の軸への答え・直す区切り。
  - 状態は 4 つ。予定（`Planned`＝表・入力の因子と水準・指摘のセル・証拠を文で持つ `PlannedBinding`・判定役も文）／結び済み・未修正（`BoundUnfixed`＝生成の表に水準を足したが製品を直していない）／結び済み・修正済み（`BoundFixed`）／答えだけ（`AnswerOnly`）。修正済みにできるのは、結び（`BranchBinding`）と判定役のある項目だけ。予定と結び済み・未修正は直す区切りを持つ。
  - 答えだけの項目（低の指摘・台帳の対象外だった高・中・過去の修正の棚卸し）は判定役・結び・証拠・直す区切りを持たず、照らす範囲（`BranchAxisItem.Range`＝領域の範囲の名前から書く方言・実装先・転送）と、範囲に入れない名前ごとにちょうど 1 つの理由（`RangeExclusions`＝`RangeExclusion(名前, Accepted / Pending, 根拠)`）を持つ。照らす範囲は、結び済みの項目の指摘のセルの範囲の代わりに入れる水準を照らす（`BranchAxisItem.CheckedTargets`）。
  - 結び（`BranchBinding`）：生成の表（台帳の部分の名前）・入力の水準（`LevelRef`＝その表の次元表にある因子と水準）・指摘のセル（必ず含む行の Id と範囲の方言・実装先）・分岐に入った証拠の名前・水準が出ない方言と理由と根拠（`AbsentTarget`。根拠は「相対パス「見出し」」か宣言のメンバー名 `型.メンバー`）。
  - 判定役は、結び済みの項目では作らない形の宣言の受け持つ守りと同じ書き方（地図の名前・テストの名前）で、同じ関数で実在を照合する。予定の項目は文のまま照合しない。
  - 証拠は名前だけを持ち、判定の関数は生成の表の側に置く（形の行は `SyncPlanBranchEvidence.ByName`。網の方言の派生が決定的な行の結果へ掛ける）。
- 照合：
  - 構造（`BranchAxisLedgerChecks.Problems`）：状態と結び・照らす範囲の組・判定役・直す区切り・領域の全部の軸にちょうど 1 つの答え・水準つきの答え（「領域の標準の軸と水準」）・方言の宣言の軸の点検・水準が出ない方言と照らす範囲に入れない名前の理由と根拠の形。両アセンブリで流す。軸の定義の問題（水準の Id の重複・照らす先も作らない理由も無い水準・両方を持つ水準）も同じ関数が見る（自己検査は `BranchAxisLedgerChecksTests.Areas_ReportBrokenLevels`）。
  - 結びと照らす先（Integration の `BranchAxisLedgerTests`）：領域の範囲の名前が製品の名前と一致すること（`AreaTargets_MatchProductNames`＝同期の計画は `DialectNames.All`・値の束縛は `RuntimeTarget` の名前・同期のエンジンは `SyncModelTransport` の名前・SQLite の判定は sqlite・EF Core は EF Core 版の `RuntimeTarget` の名前・ナビゲーションの形は `RuntimeTarget` の名前・OpenAPI は Remote・EditModel は実装先に依らないので領域の名前の定数 1 つ）・結び済みの部分が登録簿にあり台帳に結べる表であること・水準が次元表にあること・指摘のセルが必ず含む行にあること・証拠の名前があること・**項目の水準が出る方言を出力に書き、出ない方言は水準が出ない方言に理由と根拠を書く**・根拠の実在（見出しはファイルの見出しの行、メンバー名は反射）・入れる水準の照らす先（`IncludedLevels_AreCreatedOnRange`。「入れる水準の照らし方」）。
  - 判定役と地図（QuickER.Tests の `BranchAxisLedgerGuardTests`）：結び済みの判定役の実在・生成の表が影響の地図の守りにあること。
  - 指摘のセル（能力の組の網の方言の派生・`SyncPlanBranchEvidence.NetProblems`）：指摘のセルの行は範囲の方言で流れる（流れなければ赤）。修正済みなら証拠が出る。結び済み・未修正なら、その行は違反を持ち、違反はその項目の Id を指摘の名前に持つ既知の失敗の一覧の Pending（直す区切りが項目の直す区切りと同じ）に当たる。違反なしで流れたら赤（直ったのに状態を切り替えていない）。違反は DB なしの網で出る形にする（実 DB でしか出ない違反に頼ると、普段の CI で状態の切り替え忘れが見えない）。自己検査は `BranchAxisLedgerTests.NetProblems_FollowStatus`。網羅しない組は既存の一覧（網羅しない組・作らない形の宣言）で扱う。
  - 修正 AH の項目（`ah-move-first`）で配線を確かめた：製品の前寄せを外す mutation で、指摘のセル（Oracle の形の行）は静的な規則の違反 0 のまま、台帳の証拠だけが赤にした。
- 今の項目（117）：結び済み・修正済みの 16 項目と、答えだけの 101 項目。結び済み・未修正の項目と予定の項目は無い。数と Id は台帳の宣言（`BranchAxisLedgerEntries.Items`）の領域ごとの内訳で、項目を足した区切りが書き直す。
  - 結び済み・修正済み（指摘のセルの行で分岐に入った証拠が出る）：同期の計画 6＝ah-move-first（配線の確かめ）・pa1・pe1・pe3・m4-pd1・m4-pe2、値の束縛 10＝ha1・ha2・ha4・m6-json-collection・xb1・xt4・4xt2・4xt3・4xt4・4xt5。
  - 答えだけ：SQLite の判定 21＝4xs1・4xs2・xs1・xs2・xs3・xs4・xs5・xs10・pc1・pc6・m5-xsb1・m5-xs1・m5-pc1・m5-xsb3・m6-xsb6・g2-rebuild-temp-name・g2-fk-uncheckable-parent-key・m6-xsb4・m6-xsb7・4xs3・4xs4。
  - 答えだけ：同期の計画 19＝pb1・pd1・pe4・m4-pa1・m4-pc5・m4-pb2・m4-pb1・m4-pe3・m4-pc1・m4-pe5・nt1-computed-type-pk-nullability・m5-key-drop-group・m5-pe1・fix-a・fix-ah・fix-g1a・fix-el・fix-sq・old-da03e75。
  - 答えだけ：値の束縛 32＝xt1・xt2・xt5・xb3・xb4・ha3・p1・4xt1・4xt7・4xb3・tl1・tl2・tl3・m6-negated-ordering・m6-whitespace-collation・m6-string-match-guard・m6api-a2-evaluator-unwrap・m6api-a2-value-only-string-reference・m6api-a2-json-value-read・m6api-a2-equals-null-sensitive・m6api-a2-binary-span-equals・m6api-a2-ulong-floating・m6api-a2-ulong-order・m6api-a2-ulong-value-object・m6api-a2-decimal-column-ulong-value・m6api-a2-efcore-culture-comparison・fix-d3・fix-ct・fix-0924・old-ac0aecc・old-758cbbf・old-ebaa63d。
  - 答えだけ：同期のエンジン 7＝old-07e46b1・4a8・4b8・4c8・4c9・m5-sync-fk-check・m6-d5。
  - 答えだけ：EditModel 8＝m6-nea1・m6-nea7・m6-nea3・m6-nea4・m6-neb4・m6api-a1-accept-restore-input・m6api-a1-undo-delete-abandon-edit・editmodel-parent-nav-notify。
  - 答えだけ：OpenAPI 2＝m6-no2・openapi-v3-compile、ナビゲーションの形 7＝m6-ni2・m6api-a1-delete-added-under-removed・m6api-a1-hold-back-unfilled-fk・m6api-a1-second-arrival-deleted・m6api-a1-composite-key-shape・m6api-a1-readonly-collection-removed・m6-self-one-to-one、EF Core 5＝m6-held-back-own-connection・m6-own-write-excluded-blob・m6-fixup-consistent-graph・m6-update-takes-released-unique・m6-force-delete-alternate-key-changed。
  - 値の束縛の 10 項目（ha1・ha2・ha4・m6-json-collection・xb1・xt4・4xt2・4xt3・4xt4・4xt5）は値の束縛の生成の表（`GeneratedRuntime/TranslatorParityBindings`）に水準と指摘のセルの必ず含む行を足して結ぶ。指摘のセルの行は、述語の表の基底の `TranslatorParityRuntimeTestsBase.LedgerCells_FollowStatus`・`TranslatorParityEfCoreRuntimeTestsBase.LedgerCells_FollowStatus` が範囲の実装先で流し、`TranslatorParityBindingEvidence.CellProblems` が形の行と同じ規則で照合する（未修正はセルの割れが項目の Pending に当たる・修正済みは証拠が出る・セルが流れなければ赤。今の 10 項目はどれも修正済み。4xt2〜4xt5 の証拠は `vo-ordering-null-as-smallest`・`comparer-set-refused`・`equals-routed-as-comparison`・`boxed-element-type-respected`）。自己検査は `BranchAxisLedgerTests.BindingCellProblems_FollowStatus`。
  - SQL Server の QuickER 版のセル（xb1・xt4 の片方）と PostgreSQL の EF Core 版のセル（ha1・ha2）は実コンテナでだけ流れる（普段の CI の ubuntu のジョブ）。SQLite の QuickER 版（xt4）と EF Core 版（ha4）のセルはコンテナなしで流れる。
  - 修正済みの xt4 の証拠 `narrowing-cast-honoured` は、値の側の変換のセルでは C# との一致（と SQL Server で束縛した値が変換した値）、列の側の変換の行では変換を名指しした NotSupportedException を分岐に入った印とする。列の側の行は QuickER 版の既知の失敗の Accepted（`quicker-narrowing-column-cast`・docs の既知の割り切り）で受ける。

#### 領域の標準の軸と水準

台帳の項目は、領域の全部の軸に「交差させる（水準）」か「関係ない（理由）」を答える。答えの無い軸があれば赤。

- 軸（`StandardAxis`）は水準の一覧（`AxisLevel`＝Id・名前・照らす先）を持つ。照らす先（`LevelTarget`）は 3 種：生成の表の水準（`LevelTarget.Generated`＝台帳の部分の名前・因子・水準）・総当たりの生成器の形（`LevelTarget.Fuzz`＝生成器の部分の名前・形の Id。今は `SyncPlan/Fuzz` の必須の形）・決まった形の行（`LevelTarget.Row`＝札の対象の表の名前・行 Id）。照らす先を持たない水準は、作らない理由（`AxisLevel.NotCreated`＝`LevelReason` の Accepted か、後の区切りの名前つきの Pending）を持つ。照らす先と理由の両方を持つ水準・どちらも無い水準は赤。
- 交差させる答え（`AxisAnswer.Cross`）は、軸の**どの水準も入れる（`LevelInclusion`＝水準の Id）か入れない（`LevelExclusion`＝水準の Id と理由）のちょうど一方**にする。照らす先は水準の定義の側にあるので、項目は水準の Id を並べるだけで照らす先を引ける。入れない理由は Accepted（製品・DB・docs の事実で関係しない。作らない形の宣言があれば `生成器/Id` で名指しする）か Pending（後の区切りの名前が必須）。理由の空と曖昧（`FactorInventoryGuard.IsVagueReason`）は赤。
  - 入れる水準が 0 の交差は、入れない水準のどれかが Pending のときだけ許す（後の区切りで水準を作る形）。どれも Accepted なら、関係ない理由を書く。
  - 軸に水準を 1 つ足すと、その軸に交差させると答えた既存の全項目が、その水準を入れるか入れないかを答えるまで赤（遡りの仕組みの肝。自己検査の行 `BranchAxisLedgerChecksTests` の `new-level-forces-answer`）。
  - 関係ない答えは今のとおり軸ごとに理由 1 つで、水準を書くと赤。
- 範囲の軸（`LevelsFromTargets`＝値の束縛の実装先・同期の計画の方言の宣言・同期のエンジンの転送）は水準を書かず、領域の範囲の名前（`StandardAxisArea.Targets`）をそのまま水準にする。答えは `AxisAnswer.Range(軸, 宣言の点検…)` だけで書き、入れる・入れない水準と交差の相手を項目に書くと赤。結び済みの項目は結びの水準が出る方言・実装先が入れる水準で、`AbsentTargets` が入れない水準になる。答えだけの項目は照らす範囲が入れる水準で、`RangeExclusions` が入れない水準になる。
- 交差の相手（`AxisAnswer.Cross` の `with`）：生成の表の因子と水準を名指しすると、その軸の入れる水準を照らすとき組に足す（例：列の変更の種類の水準と `ReferencingFks=1`）。
- 方言の宣言の軸（`RequiresDeclarationCheck`）の交差には、水準の選び方の点検（`DeclarationCheck`＝直した分岐が読む方言の宣言 `型.メンバー`・真の方言と偽の方言で答えが変わる水準）を 1 つ以上書く。判定役（静的な規則・網の関係）がその宣言を読むか（`JudgeReads`）も書き、読むなら実 DB の行か宣言を読まない独立の写しの行（`Witness`）を名指しする（判定役が製品と同じ宣言で予言すると、水準を足しても DB なしの網は緑のまま残る）。名指しできる行は、実 DB の段を持つ期待の行・形の行の必ず含む行・独立の写しの行の一覧（`BranchAxisLedgerTests` の `WitnessTables`）。読むかどうかの正しさは機械で照合しない（レビューが判定役のコードを読む）。
  - 宣言の値が見ていない性質（例：SQL Server の計算列を主キーへ入れられるかは式の性質でも決まるのに、宣言 `ComputedColumnInPrimaryKey` は NULL 許容だけを見る）は、点検に後の区切りの Pending（`DeclarationCheck.Pendings`＝`LevelReason.Pending(区切り, 理由)`）を持たせて残す。範囲の軸の水準（方言）は範囲から外さない（`RangeExclusions` に書くとその方言を照らす範囲から外すことになる）。Pending でない理由・区切りの名前の無い Pending・理由の空と曖昧は赤。Pending の一覧には、水準の欄を宣言の `型.メンバー` にして並ぶ。

| 領域 | 範囲の名前 | 軸（水準の例） |
|---|---|---|
| 値の束縛（value-binding） | `RuntimeTarget` の名前 | 列の型・値のプール（Kind・端数・刻みの外・範囲の端・null の値）・値の数（単一・リスト・配列）・値の形（定数・捕捉・メソッドの呼び出し・ラムダ・縮める変換）・列の側の形（素の列・日付部品・型変換・値オブジェクト・列どうし）・比べ方・クエリの経路（LinqQuery・ExecuteDelete・ExecuteUpdate・SaveChanges）・条件の出どころ（簡易 DSL のエミッタ・手書きの LINQ）・書き手（生成・利用者の partial・比較器・StringComparison の引数）・否定と短絡・構成の既定・ドライバ・実装先（範囲の軸） |
| 同期の計画（sync-plan） | `DialectNames.All` | 方言の宣言（範囲の軸）・文の由来（選んだ・暗黙・再構築・外部キーの作り直しの定義の違い）・データ（行なし・一部が NULL の重複・孤児）・参照アクション・キーの種類（主キー・一意制約・rowid の別名・DESC・WITHOUT ROWID・名前の無い双子・計算列を含むキー）・列の変更の種類（型の種類・整数の幅・文字列の長さ・精度とスケール・NULL 許容・列の削除・生成列が読む列の削除・型の綴りだけ）・名前の範囲（同じ表・別の表・別のスキーマ・方言の名前の範囲・区切った名前）・向きと位置（親の側・子の側・キーの先頭・キーの真ん中） |
| 同期のエンジン（sync-engine） | `SyncModelTransport` の名前 | 文の組み立て方（リポジトリの行・グラフ保存・一括挿入・生 SQL・キーと blob を 1 つの文・Save フックの中）・操作の時点・途中の状態（未送信・写し待ちの blob・捨てた・保留・失敗した実行の後）・転送（範囲の軸）・ポリシーとモード・表の形・端末の DB のエンジンの外の物（同期しない表の参照・外部キーを検査できない無関係な表・同期する表に関わる表）・行の出どころ（降ろした・捨ててキーで読んだ・未送信） |
| SQLite の判定（sqlite-judgment） | sqlite | 物の種類・写せるか・名前の形（大文字小文字の双子・ASCII の外）・変更の種類・操作の時点・後ろに続く文（ATTACH・VACUUM INTO など）・キーの照合順序と種類・文ごとの表のオプション（STRICT・WITHOUT ROWID × 作り直し・列の追加・上の物） |
| EF Core（ef-core） | EF Core 版の `RuntimeTarget` の名前 | グラフ保存の手・文脈と接続の貸し出し・関係の形・実装先（範囲の軸） |
| OpenAPI（openapi） | Remote | スカラーの型・操作の種類 |
| EditModel（editmodel） | 領域の名前の定数 | 操作の並び・跨ぐもの |
| ナビゲーションの形（navigation） | `RuntimeTarget` の名前 | 関係の形・実装先（範囲の軸） |

- どの領域も項目を持つ（数と Id は上の「今の項目」）。項目を足すのは、その領域の修正の区切り。

- 水準の全部の一覧は宣言（`BranchAxisLedgerEntries.Areas`）が正本で、ここには写さない。

#### 入れる水準の照らし方

`BranchAxisLedgerTests.IncludedLevels_AreCreatedOnRange` が、入れる水準ごとに、軸の水準の照らす先と項目の側で足した照らす先（`LevelInclusion.ExtraTargets`）を、入れる水準を照らす範囲（結び済みは指摘のセルの範囲・答えだけは照らす範囲）で照らす。どの照らす先も範囲のどこかで作る・流すことを求める。

- 生成の表の水準：既定は「水準の 1 因子 × 範囲の方言・実装先」で、生成の表の `CreatesLevels` が作るかを照らす（緩い定義）。結びの全部の因子を組にする厳しい定義は、カバリング配列が保証しない組の「行が無いだけ」の偽の赤が多く（フェーズ 1 の比較で 22 件・どれも雑音）、採らなかった。交差の相手を名指しした答えは、相手の因子を全部置ける生成の表の照らす先だけで通る（総当たりの形・決まった形の行は相手を置けないので、相手のある答えの水準を通さない＝自己検査の行 `with-partner-fuzz-only`・`with-partner-row-only`）。4PE2 の形（MySQL では作るが Oracle のセルでは作らない）はこの照らし方で赤になる（ah-move-first の精度とスケールを入れる水準にすると赤）。
- 総当たりの形：形の Id が必須の形の一覧にあり、範囲の方言で必須（`FuzzShape.RequiredFor(方言, realDatabase: false)`）であること。
- 決まった形の行：行が札の対象の表にあり、範囲の方言・実装先を流すこと（行ごとの範囲は `BranchAxisLedgerTests` の `RowTables`。同期のモデルのシナリオは宣言した転送、同期のエンジンの 4 つの表は直結だけ）。
- 照らす先は出どころの名前で 2 つのアセンブリに分けて照らす。QuickER.Tests で照らす出どころは台帳の宣言 `BranchAxisLedgerEntries.QuickErTestsTargetTables`（今は EditModel の操作の列のエンジン `GeneratedRuntime/EditModelOps` と EditModel のシナリオの表 `EditModelScenarios`）で、ほかは Integration で照らす。EditModel の操作の列のエンジンは、網羅の計数の次元表に段 4（受け入れの後の戻しとその後の手）の因子 `Stage4` を足した台帳の照らす先の表（`EditModelOpDimensions.BuildLedgerTable`）で照らす（段 4 は判定役が受け入れの後の形から決めるので網羅の計数には入れず、軸の水準「戻しを跨ぐ」だけがこの因子を照らす）。照らし方は両方とも `BranchAxisLedgerChecks.LevelTargetProblems`（出どころは `LevelTargetSources`）の 1 つで、QuickER.Tests は `BranchAxisLedgerGuardTests.LevelTargets_InQuickErTests_AreCreatedOnRange`、Integration は `BranchAxisLedgerTests.IncludedLevels_AreCreatedOnRange` が呼ぶ。入れる水準の照らす先が両方の側にまたがると両方で赤、照らす先の無い入れる水準と生成の表の照らす先の無い答えの交差の相手は Integration だけが照らす。宣言にある名前が QuickER.Tests の出どころに無ければ QuickER.Tests で、Integration の出どころにもあれば Integration で赤（`BranchAxisLedgerTests.QuickErTestsTargetTables_AreNotIntegrationSources`）。自己検査は `BranchAxisLedgerChecksTests.LevelTargets_AreSplitBySourceBetweenAssemblies`。
- 照らす先の単位の引き換え：照らす先は軸の水準の単位で持つので、照合は「その水準をどこかが範囲で流す」までで、「この項目の分岐をその水準で通す」ことは照らさない（とくに決まった形の行は、軸の水準に結んだ行が 1 つあれば、交差するすべての項目がその行で通る）。結びのある項目の指摘のセルの水準は、項目の側の照らす先（結びの行）で照らす。
- 出力に Pending の一覧（`BranchAxisLedgerChecks.Pendings`＝軸の定義の作らない理由・項目の入れない水準・宣言の点検の Pending・答えだけの項目の照らす範囲に入れない名前の Pending）を毎回書く。後の修正の区切り（同期の計画・値の束縛と翻訳器・SQLite の判定・同期エンジン）の最初のフェーズで生成の表の水準になっているかを、効果測定の前に数える。
- 自己検査は `BranchAxisLedgerTests.LevelTargetProblems_NameEveryShape`（照らす先の種類ごとに、作る・作らない・無い・範囲で流さない・項目の側の照らす先・答えだけの照らす範囲・交差の相手・実 DB の行の名指しの形を並べた行）と `BranchAxisLedgerChecksTests`（`Structure_ReportsBrokenItems`・`Areas_ReportBrokenLevels`・`Pendings_ListDefinitionsAndAnswers`・`Pendings_ListRangeExclusionsOfAnswerOnlyItems`・`Pendings_ListDeclarationCheckPendings`・`AreaTarget_ForcesAnswerOnlyExclusion`。行 `crossing-level-unanswered`・`crossing-level-both`・`crossing-without-included-with-pending`・`crossing-without-included-accepted-only`・`declaration-reads-without-witness`・`declaration-pending-without-slice`・`declaration-pending-reason-empty`・`declaration-pending-accepted`・`answer-only-without-range`・`answer-only-range-exclusion-missing`・`range-axis-answer-on-bound-item` ほか）。

過去の修正 5 つを一覧に当てた結果（どの軸の答えが欠けて直し残しになったか。軸を水準で持つ前の振り返り）：

| 修正 | 直し残し | 欠けていた軸の答え | 一覧の過不足 |
|---|---|---|---|
| G1a（断られうる文の名指し） | PA1（Oracle の NULL の一意） | データ（一部が NULL の重複）× 方言の宣言（NULL を重複とみなすか） | 足りる |
| AH（前寄せ） | PE1（MySQL の文字列の長さだけの変更） | 方言の宣言（外し直しの方言）× 列の変更の種類 | **列の変更の種類が無かった** → 足した |
| EL（SET DEFAULT の警告） | PE3（暗黙の付け直し） | 文の由来（暗黙の付け直し）× 参照アクション | 足りる |
| D3（PostgreSQL の date のパラメータ） | HA1・HA2 | 値のプール（Kind）・値の数（リスト） | 足りる |
| CT（SQLite の整数と decimal の等値） | HA4 | 値の形（ラムダを含む式） | 足りる |

- 4 回目の直し残しの 7 件は、4PE2（精度とスケール）と 4XT2（値オブジェクトの列）が軸の問いの文にあったのに答えで選び落とした形、4PB2 は名前の範囲の軸が無かった形。前の 2 つは水準として起こし（ah-move-first の精度とスケールは Pending）、名前の範囲は軸を新設した。

#### 修正の受け入れの手順

1. 直し残しの指摘を台帳に予定の項目として載せる（全軸に答え、交差させる軸はどの水準も入れるか入れないかを答える）。低の指摘と、結ぶ表の無い指摘は答えだけの項目で載せる。
2. 区切りの最初のフェーズで、生成の表に入力の水準を足して結ぶ（結び済み・未修正。生成の表に足した水準と必ず含む行は札を持つ）。答えの Pending が名指す区切りなら、その水準も生成の表に足す。遡りの確かめ：水準を足すと指摘のセルの行が赤になり、同じセルの再現でない行も赤になる。赤は網の既知の失敗の一覧の Pending（指摘の名前＝項目の Id・直す区切り＝項目の直す区切り）で受けて緑にする。
3. 直して修正済みにする（指摘のセルの行で証拠が出る）。
- 指示書には指摘ごとに台帳の項目の Id を書く（札の外の表・単発の Fact で受けるときも、答えだけの項目を名指しする）。
- 残る道（この仕組みで塞がないもの）：
  - 軸の水準の一覧そのものが足りない形（水準が一覧に無ければ、答えでも照合でも見えない）。効果測定の指摘ごとの「足りなかった軸の水準」の欄と、効果測定のたびに 1 領域ずつ台帳の外の過去の修正を標準の軸に当てる棚卸しで一覧を育てる。
  - 札の外の表（簡易 DSL の総当たりの単位・`QueryConditionCSharpEmitterTests`・`CodegenCaseTests`）と単発の Fact での受け入れ。指示書の台帳の Id の欄とレビューの点検で受ける。
  - 判定役が読む宣言（`JudgeReads`）の正しさ。レビューが判定役のコードを読んで確かめる。
  - 照らす先の単位の引き換え（「入れる水準の照らし方」）。
  - 台帳に領域の無い候補（MCP のツールの入口）。答えだけの項目は領域の全部の軸に答える形なので、領域なしには作れない。受け入れは札の外の行（実装先どうしの一致の決まった形・SQL Server の系統のケース・`DiagramEdit/Tools`）で受け、指示書とレビューで考えた隣の場合（軸の組）を残す。領域と標準の軸を足すのは、その領域の直し残しが続いたときの区切り。
- 次の効果測定の目標：台帳に載せた項目の隣の枝の中以上が 1 件以下、2 領域（値の束縛・同期の計画）の直し残しの中以上が 4 回目の 7 件から減ること。
- ガード：両アセンブリの `RowBaselineDriftTests`・QuickER.Tests の `BranchAxisLedgerGuardTests`・Integration の `BranchAxisLedgerTests`・能力の組の網の決定的な行の照合（`SyncPlanBranchEvidence.NetProblems`）。自己検査は `ScenarioRowBaselineTests`（札の無い新しい行・壊れた札・新しい行のレビューの指摘・対照の札の照らす行・写しに無い表を名指しし、書き直しが Id も表も足さないことを確かめる）と `BranchAxisLedgerChecksTests`（壊した項目・壊した軸の水準・架空の判定役・地図に無い生成の表を名指しし、整った台帳を通す）と `BranchAxisLedgerTests.LevelTargetProblems_NameEveryShape`。mutation 実証済み（札なしの行・種別なし・行の削除と書き直し・表の項目の削除と書き直し・必ず含む行の削除・製品の前寄せの除去・状態と判定役の 4 通り・水準が出ない方言・根拠・軸の答え・水準の答え漏れと二重・入れない理由の空と区切りなし・照らす先の作らない形と無い形・軸への水準の追加・判定役の読む宣言の名指しなしと実 DB でない行・答えだけの照らす範囲の欠け・新しい行のレビューの指摘・対照の札の照らす行の欠けと架空の行）。

#### 後から足した軸の未点検と台帳より前の候補

- 軸を後から足すと、既存の項目は答えが無くて赤になる。後から足した軸は答える区切りの名前（`StandardAxis.UncheckedIn`）を持ち、答えの無い（項目, 軸）を未点検として許す。許すのは、減るだけの写し `scope-baseline.json` の種類 unchecked の行（`unchecked/{項目}/{軸}`・理由を持たないので指紋なし）にあるものだけ。新しい項目は写しに行を足せないので、足した軸にも答える。既存の項目が答えると写しの行が当たらなくなって赤になり、書き直しで落とす。
  - 答えの無い組を集めるのは `BranchAxisLedgerChecks.UncheckedAnswers` の 1 か所で、Pending の一覧（水準の欄は「未点検」・区切りは `UncheckedIn`）と写しの行が共有する。`UncheckedIn` が空白の軸は赤（答えの無い項目も赤）。
  - 未点検の行は写しを最初に作るときだけ足した（テストの出力の「写しに無い主張: unchecked …」の行をまとめ、書き直しの手順で書式を正規化）。以後は書き直しも手でも足さない。
  - 今の未点検の軸は、値の束縛の書き手・否定と短絡・構成の既定・ドライバ、同期の計画の向きと位置、同期のエンジンの行の出どころ、SQLite の判定の文ごとの表のオプション（答える区切りは宣言の `UncheckedIn`）。
  - 値の束縛のドライバの軸が問うのは、直した分岐が読むドライバの性質（パラメータの型の推定・接続のイベントなど）。実装先の軸（範囲の軸）の答えはこの軸の答えにならない（実装先を全部入れても、ドライバの性質の水準を 1 つも照らさない）。答える区切りは、直した分岐が読むドライバの性質を水準として選ぶ。
- 台帳より前の修正の隣の枝は、候補（`BranchAxisLedgerCandidates.All`・`BranchAxisCandidate`＝Id・コミット・領域・隣の枝の文・きっかけの指摘）に覚える。候補は標準の軸に答えず、照らす先も持たない。修正の区切りが台帳の項目にしたら候補を消す。
  - 置き場所は Integration の直下の `BranchAxisLedgerCandidates.cs`（純粋なデータ）。台帳の宣言と同じく QuickER.Tests へ逆向きにリンクし、CLAUDE.md の照合の行 Id の本文から名前で外す（`BranchAxisLedgerChecks.IsDeclarationFileName`）。
  - 照合は `BranchAxisLedgerChecks.CandidateProblems`：Id の形と重複・コミットの形（16 進 7〜40 桁）・領域の実在・隣の枝の文の空と曖昧・きっかけの指摘の空・同じ指摘が項目にもあること（項目の指摘の文に候補の指摘の文字列が序数で現れる）。
- ガード：`BranchAxisLedgerGuardTests.Candidates_AreWellFormed`（出力に候補の一覧を書く）・`RowBaselineDriftTests.ScopeBaselineDrift_ListsOnlyUnscopedClaims`・両アセンブリの `Ledger_IsWellFormed`（未点検を許す軸の答えの無さ）。自己検査は `BranchAxisLedgerChecksTests.UncheckedAxis_ToleratesMissingAnswersOnlyThroughBaseline`（未点検を許す軸だけが答えの無さを許し、許さない軸と区切りが空白の軸は赤・Pending の一覧と写しの行に並べ・写しに無い行は赤で書き直しが足さず・答えた後に残った行は赤で書き直しが落とす）・`BranchAxisLedgerChecksTests.Candidates_ReportBrokenCandidates`（行 `candidate-valid`・`candidate-bad-id`・`candidate-duplicate`・`candidate-bad-commit`・`candidate-unknown-area`・`candidate-vague-branch`・`candidate-empty-finding`・`candidate-overlaps-item`）。

#### 根拠の範囲

「関係ない」「入れない」「作らない」の否定の主張は、確かめた範囲（`EvidenceScope`）を箱の並びで書く。型は `Engines/EvidenceScope.cs`。

- 範囲の全体（`ScopeUniverse`）は台帳の領域ごとに 1 つ（`StandardAxisArea.Universe`）。次元（`ScopeDimension`）ごとに値を全部列挙し、「全部」を表す値を持たない。成り立たない組（`ScopeImpossible`）は箱と理由で書く。今の全体は `BranchAxisLedgerEntries` の 8 つ（値の束縛＝実装先 × 書き手 × 構成・同期の計画＝方言 × 型の系統 × 位置・同期のエンジン＝転送 × 行の出どころ・SQLite の判定＝接続 × 文・EF Core＝EF Core 版の実装先 × 構成・OpenAPI＝説明書 × サーバーの裏・EditModel＝組み立て × 呼び出し手・ナビゲーションの形＝実装先 × 操作）。
  - 値の束縛の構成は 4 つ（製品の既定・EF Core の版の既定・EF Core のプロバイダのオプション・ADO のドライバの接続のオプション）。成り立たない組は QuickER 版（ADO）・インメモリ × EF Core の構成 2 つと、インメモリ × ドライバの接続のオプションだけで、リモートはサーバーが QuickER 版・EF Core 版のどちらでもあるので全部の構成が成り立つ。
  - 次元は、値の正本（`ScopeDimension.Canonical`＝製品の列挙・名前の一覧の名前）と、正本を持たない理由（`ScopeDimension.NoCanonicalReason`）のちょうど一方を持つ（形は `EvidenceScopes.UniverseProblems`）。正本を持つ次元（実装先＝`RuntimeTarget`〔EF Core の領域は EF Core 版の実装先だけ＝`RuntimeTarget.EfCore`〕・転送＝`SyncModelTransport`・方言＝`DialectNames.All`）は、Integration の `BranchAxisLedgerTests.ScopeUniverses_MatchProductNames` が正本と同じ集合であることと、知っている正本がどれも名指されることを照らす（正本に値を足して全体を書き忘れると、新しい値を確かめていない主張が全体を覆うとして通るため）。
- 範囲は、確かめた箱（`Checked`）と覆わない箱（`Gaps`＝`ScopeGap`）を持つ。箱（`ScopeBox`）はどの次元の値も列挙する（次元を省くと赤）。照合は、範囲の全体の成り立つ点を全部数える総当たり（`EvidenceScopes.ScopeProblems`）：成り立つ点は確かめた箱か覆わない箱のどちらかちょうど一方にあり、成り立たない点を箱に含めない。
  - 覆わない箱の理由は Pending だけ（後の区切りで確かめる）。関係ない答え（`AxisAnswer.Irrelevant`）と Accepted の理由は覆わない箱を持てない。部分だけ関係ない答え（`AxisAnswer.IrrelevantWithin`）は覆わない箱を 1 つ以上持つ。交差させる答えは範囲を持たない。
  - 範囲を書ける主張：関係ない答え・入れない水準の理由・照らす範囲に入れない名前の理由・軸の水準の作らない理由（`LevelReason.Within`）・作らない形（`NotGeneratedShape.Within`。宣言が領域を持つときだけ）。
  - 覆わない箱は Pending の一覧（`BranchAxisLedgerChecks.Pendings`）に、水準の欄を「範囲 箱」にして並ぶ。
- 範囲を書いていない主張は、減るだけの写し `tests/QuickER.Tests/scope-baseline.json`（eol=lf）にだけ置ける。行は種類（irrelevant・excluded・range・level-def・not-generated・unchecked）ごとに `Id#指紋`（指紋は理由の SHA-256 の先頭 8 桁。unchecked は理由を持たないので Id だけ＝「後から足した軸の未点検と台帳より前の候補」）。照合は両方向に厳しい：写しに無い範囲の無い主張（新しい主張・理由を書き直した主張）は赤、写しの行に当たる主張が無ければ赤。
  - 書き直し（`QUICKER_REGEN_FIXTURES`）は今も当たる行だけを残して書き、行を足さない。写しのファイルが無ければ書かない（範囲の無い主張の全部をテストの出力に `写しに無い主張: 種類 Id#指紋` の形で書く）。
  - 修正の区切りの使い方：主張に範囲を書くと写しの行が当たらなくなって赤になるので、書き直しで落とす。落とした行の数を報告に書く。既存の主張の理由を書き直すときも範囲を書く（指紋が変わり、写しに戻せない）。
- ガード：`BranchAxisLedgerGuardTests.EvidenceScopes_AreWellFormed`（台帳と作らない形の宣言の範囲の全部）・`RowBaselineDriftTests.ScopeBaselineDrift_ListsOnlyUnscopedClaims`。自己検査は `BranchAxisLedgerChecksTests.EvidenceScopes_ReportBrokenClaims`（行 `scope-irrelevant-value-removed`・`scope-dimension-omitted`・`scope-impossible-point`・`scope-irrelevant-with-gap`・`scope-within-without-gap`・`scope-gap-accepted`・`scope-overlap`・`scope-crossing-answer`・`universe-missing`・`universe-dimension-canonical-and-reason`・`universe-dimension-neither`・`universe-dimension-vague-reason`・`shape-accepted-with-gap` ほか）・`BranchAxisLedgerChecksTests.ScopeBaseline_ChecksBothWaysAndNeverAdds`・`BranchAxisLedgerChecksTests.Pendings_ListScopeGaps`・`NotGeneratedTests`（行 `missing-area`・`area-and-no-area-reason`・`vague-no-area-reason`・`scope-without-area`・`valid-area`）。

#### テストが書く既知の乖離と保守側の名指し

台帳と作らない形の宣言の外（テストのコメント・XmlDoc・文字列）に書く否定の主張も名指しする。製品の誤りを「既知の乖離」と書いて SQL の文で固定すると、修正の区切りがそれを正しい振る舞いと読んで見落とす（6 回目の効果測定の 6XTA1）。「保守側」は判断によって向きが逆になる（同じ「断られるとみなす」が、前寄せでは文を先頭へ移す側、除外では項目を外す側に倒れる）ので、どの判断の保守側かを書かないと読み違える（6PE1）。規則は `SourceRules.Claims.cs`。

- 既知の乖離（`rule:known-divergence-named`）：「既知の乖離」「既知の割り切り」「既知の制限」（英語は known divergence・known limitation を大文字小文字を無視して）と書く塊は、同じ塊に正しい名指しを 1 つ以上持つ。
  - 塊は、続いたコメントの行（空の行で切る・1 つのドキュメントコメント）か 1 つの文字列（`+` の連結と括弧と補間の文字の部分をつないだもの）。`<c>`・バッククォートは外して読む。条件コンパイルのどの分岐も読む。
  - docs の名指し：`docs/{ファイル}.md「見出し」`。見出しがファイルにちょうど 1 つあり、その節（下の段の見出しを含む）が既知の乖離の見出しか、`**既知の割り切り**`・`**Known limitation` の段落を持つ。「既知の制限」のように同じ見出しが何度も出る節は、上の段の見出しを名指す。
  - 台帳の名指し：`ledger:{項目}/{軸}/{水準}`（入れない水準）か `ledger:{項目}/range/{名前}`（照らす範囲に入れない名前）で、理由が Accepted のもの。Pending は直す予定の誤りなので名指しにならない（作らない形の宣言の Pending に書く）。
  - 製品の誤りは既知の乖離と書かない：作らない形の宣言の Pending（直す区切りつき）に書き、誤りの形を固定する表明は置かない。
- 保守側（`rule:conservative-side-names-decision`）：「保守側」は必ず「保守側（判断）」の形にし、判断の語は正本の一覧 `SourceRules.ConservativeDecisions`（前寄せ・除外・警告・名指し・取込・断り・外し直し）から書く（2 つ以上は `・` で並べる）。語を足すときは一覧に足す。
- 範囲：tests/ の C#（生成物・規則と自己検査のファイルを除く）。台帳の宣言と作らない形の宣言のファイルは外す（理由の文の指紋が減るだけの写しに載り、書き換えると写しを失う。宣言の否定の主張は「根拠の範囲」の照合が受ける）。今の既知の一覧は 3 件（実 DB の型の表が docs の見出しを英語と日本語の引数で名指す形の 2 件と、行の説明が src の CLAUDE.md の節を名指し、その見出しそのものが語である 1 件）。
- ガード：`SourceRuleTests`（`rule:known-divergence-named`・`rule:conservative-side-names-decision`。空振りの検知は候補の数の下限）。自己検査は `SourceRuleTests` の行 `known-divergence-named-forms`・`known-divergence-named-inactive-branch`・`conservative-side-names-decision-forms`・`conservative-side-names-decision-inactive-branch`。

## 共有の土台

同じことを別々に書いていたテストの土台は、共有の部品を通す。置き場所は `tests/QuickER.Tests` の中。Integration は WPF に依存しない部品だけを Compile のリンクで使う。

1. 生成コードのコンパイル：`CodeGen.CSharp/GeneratedCodeCompiler`（`Compile` / `CompileProject` / `CompileWithExtraSources` / `CreateCompilation` / `CompileAndLoad` と、依存を絞った参照集合でコンパイルする `Emit`。構文木のパースは中の 1 か所だけ）と `CodeGen.CSharp/RuntimeReferenceSet`。
   - 構文木はリストへ確定してから `CSharpCompilation.Create` へ渡す（`ParseAll`）。`Create` は受け取った列挙を中で 3 回なめるので、遅延の `Select` のまま渡すと同じファイルを 3 回パースする（生成の構成のエンジンでパースの時間が約 1.8 倍）。結果は変わらず遅くなるだけなので、ガードは置かない。
   - `RuntimeReferenceSet` は、TPA から ADO・EF Core・DI（指定があれば配布ランタイムの `QuickER.Runtime*`）を外し、許す依存だけを戻す参照集合。許さない ADO・EF Core は、その名前空間（`Microsoft.Data.SqlClient`・`Microsoft.Data.Sqlite`・`Microsoft.EntityFrameworkCore`）に型を宣言するアセンブリをメタデータで見つけて全部外す（`Microsoft.Data.SqlClient.Extensions.Abstractions`・`Npgsql.EntityFrameworkCore.PostgreSQL` などの名前の違う衛星が同じ名前空間に型を置くので、ファイル名だけで外すと許さない依存の `using` が解決されてしまう）。ガード：`RuntimePackageSourceRendererTests` の `Render*_Compiles*`（パッケージ用ソースへ許さない依存の `using` を足すと赤）
   - `Full` は何も外さない集合で、GeneratedCodeCompiler が使う。生成の構成のエンジンのパッケージ参照のコンパイル（`CodegenConfig/Judges/CompileJudge.cs`。`CodegenCaseTests` の行 `compile-package-*`）は 9 つの構成を使う（`QuickER.Runtime*` も外す＝その場でコンパイルした同じ型と CS0433 で衝突させない）。`RuntimePackageSourceRendererTests` は `Create(…, excludeRuntimePackages: false)` を使う。Integration は 2 つともリンクする。
2. 2 つのツールホスト：`TestSupport/TwoHostToolHarness`（WPF 依存なので Engines/ の外）。
   - ホストを行列の軸 `MatrixAxis<IToolHostAdapter>` として登録する。正本の列挙は `ToolHostKind { Gui, File }`。
   - ホストごとに違う部分（ツールの実行・現在の図・図への直接の書き込み）は `ToolHostSession` の抽象メンバー。GUI のセッションは方言を指定せず（MainViewModel の既定）、File は呼び出し側の方言で図ファイルを作る。
   - 使うのは `ToolScenarioTests`（`OpenAligned`＝GUI も 5 方言のレジストリと画面を出さないダイアログで行の方言の図を開き、開けなければ例外・`ToolHostSession.WroteDiagram`＝GUI は Undo の世代と未保存の状態・File はファイルのバイトと、呼び出しの前に過去の固定の値へ戻した更新日時で「図を書いたか」を見る＝同じ内容の書き直しも書いたとみなす）・`NameIdentityToolFuzzTests`・`ErDiagramToolHostParityTests`・`ConstraintNameCreationPathTests`。Parity は 2 つのホストを同時に持って 1 手ずつ比べる。CNCP は DDL と同じ名前を独立の期待値として照合する。ホストどうしを比べるだけでは両方が同時に退行しても緑のままなので、作成経路の照合を Parity へ載せない。
   - `TestSupport/ToolHostAxisGuardTests` は、`ToolHostKind` を引数に取る Theory を反射で集め、ほかの引数の組ごとに軸の全ホストの行（InlineData・MemberData・ClassData）があることを照合する。
   - 前提の図ファイルは `TestSupport/DiagramFiles.Create`（WPF 非依存・create_diagram を実行して成功を表明する）で作る。create_diagram そのものを確かめるテストは使わない。
3. 引数の形の総当たり：`TestSupport/ToolArgumentShapeFuzzRunner`（WPF 非依存）。順は「スキーマの必須と手書きの必須の一覧の照合 → ベースライン → 崩したケース → `KnownCaseLedger` → 3 つの表明 → 台帳の古い項目 → 網羅の計数 → 最低件数」。3 つの入口は `Entrance` の抽象メンバーと、ツールごとの手書きの必須の一覧（`Tool.Required`。崩す元と入口の検査が同じスキーマを読む同語反復を破る＝`src/QuickER.Mcp/CLAUDE.md`「ツールの引数の形の検査」）だけを渡す。
4. ツール定義の英語のガード：`PhraseTests`（英語の行 `tool-definitions-*`＝ツール定義の出どころごとの行。文言の表 `TestSupport/Guards/EnglishTextRows.Mcp.cs`）。
5. 生成オプション・設定のキー：`TestSupport/OptionKeys`（`Writable` / `IsWritable`＝公開の setter か init を持つ公開のインスタンスのプロパティ）。設定 JSON の照合・CLI のフラグ表・GUI の設定の照合と、因子の棚卸しの `CodeGenerationOptions` の軸が使う。
6. テストの一時フォルダ：`TestSupport/TestTempFolder`（TEMP 直下の固定名の親フォルダ＝`TestTempFolder.Root` の下に guid の名前のフォルダを作り、破棄で中身ごと消す。消せないときは黙って残す）。Integration も同じ 1 ファイルを Compile リンクで使う。
   - テストは一時フォルダを自分で組まない（親の名前のリテラル・`Directory.CreateTempSubdirectory` を書かない）。写すと消し忘れと失敗の経路での消し損ねも写り、%TEMP% に残りが溜まる。作るフォルダはインスタンス（クラスのフィールド＋ Dispose か `using var`）で作る。作らない偽のパス（存在の判定を差し込むもの）だけは `TestTempFolder.Root` から組む。ガード：`SourceRuleTests`（規則 `test-temp-folder-root-copies`。tests の全体の、親の名前を含む文字列リテラル・補間の文字の部分と `CreateTempSubdirectory` の呼び出しを構文木で数える＝条件コンパイルのどの分岐も読む）。
   - TEMP 直下に同じ前置きの名前を並べると 8.3 の短い名前がぶつかり、フォルダ 1 つの作成に数百 ms かかるので、直下には固定名の親だけを置く。
   - ファイルを掴むもの（テストが開いた SQLite の接続のプールなど）は作ったテストの側で放す（例：`SqliteTempDatabase` の Dispose）。製品が SQLite のファイルを開く接続はプールしない（`src/QuickER.Provider.Sqlite/CLAUDE.md`「ファイルを掴まない接続」）ので、製品の操作の後に放す手当ては要らない。
   - TEMP を空のフォルダへ向けた全件の実行で、残るのは次のものだけ（中身のある残りは 0）。
     - 空の親フォルダ（`TestTempFolder.Root` ほか、テストが固定名で作る親）。並列の実行が共有する根なので、テストの側で消すと他の実行の作成と競う。
     - dotnet CLI が `dotnet test` のたびに書くワークロードのログ（`Microsoft.NET.Workload_<pid>_<時刻>.log`）。テストのものではない。
     - まれに `MockPreviewPanelRuntimeTests` の WebView2 のユーザーデータ（`userdata\EBWebView`）。ブラウザプロセスの終了を最大 30 秒待ち、削除を 10 秒やり直しても、負荷の高い全件の中では描画・GPU の子プロセスがまだ掴んでいることがある。上限を延ばしても負荷しだいで超える点は変わらず、テストの終わりが遅れるだけなので、消せないものとして残す。
   - 古い版のコードを流した実行（計測で直す前の版を流すなど）は、その版の残りを本物の %TEMP% に残す。古い版は直せないので、次の実行の始めに古い残りを消す掃除は入れていない（消すかどうかは利用者が決める）。
7. ソースの走査のガード：`TestSupport/GuardKnownList.AssertMatches`（見つかった出現と理由つきの既知の一覧を件数まで 2 方向で照合する。Integration も機能 × 実装先の行列の名前の規則で同じ 1 ファイルを Compile のリンクで使う）と `TestSupport/SourceFiles`（ガードが読むファイルの列挙と、bin / obj の判定 `IsBuildOutput` と src・tests のプロジェクトの集め方 `ProjectFiles` の唯一の場所。パースはしない）。ソースの規則は規則の表（`TestSupport/Guards/`・「ソースを走査するガード」）の行にし、走査・照合・報告は表の 1 か所が持つ。表へ移していないガードは、条件コンパイルの全分岐を読む `ConditionalSourceParse` / `SourceSymbolScan` を自分で呼ぶ。

8. テストホストの GC：`QuickER.Tests` の csproj は `ServerGarbageCollection` を true にする（runtimeconfig の `System.GC.Server` 経由で testhost に効く）。
   - 理由：並列の全件実行では、生成コードのコンパイル・emit と総当たりが大量に割り当てる。既定のワークステーション GC では CPU の使用率が 3 割前後のまま GC の待ちで止まり、1 行の時間が単独で流したときの 2〜8 倍に伸びる。サーバー GC にすると全件の壁時計がおよそ半分になる（24 論理コアの開発機で 281 秒 → 139 秒）。testhost のメモリの最大は 322 MB から 535 MB に増える。
   - CPU の数で効き方が変わる（コアの少ない CI では差が小さくなる見込み）。
   - ガード：`SourceRuleTests`（規則 `test-host-server-gc`）・`rule:test-host-server-gc`・`rule:test-temp-folder-root-copies`。csproj を XML として読み、コメントの中の表記・条件つきの設定・true でない値は数えない（自己検査の行 `test-host-server-gc-forms`）。設定を消しても false にしても赤になる。

統合の前後で、該当テストのケースの数と合否は同じ（`-list full -preEnumerateTheories` と実行結果の照合）。mutation 実証済み（obj に置いた禁止の呼び出しは bin / obj の判定を外したときだけ赤）。

## MTP の実行器

- テストは Microsoft.Testing.Platform（MTP）で動かす。`global.json` の `test.runner` が `Microsoft.Testing.Platform`、2 つのテストのプロジェクトが `xunit.v3.mtp-v2` と `UseMicrosoftTestingPlatformRunner`（xunit の入口をこの値で MTP にする）と `OutputType` Exe と `IsTestProject`（以前は Microsoft.NET.Test.Sdk が付けていた印。Stryker.NET はこれでテストのプロジェクトを見分け、無いと初回のテスト実行が 0 件で止まる）を持つ。Microsoft.NET.Test.Sdk・xunit.runner.visualstudio・coverlet.collector（VSTest の部品）は持たない。
  - 混在させない：`dotnet test` を MTP にすると、VSTest のままのプロジェクトは `dotnet test QuickER.slnx` から黙って外れ、件数にも出ない（切り替えのときに実際に Integration が消えた）。
  - Stryker.NET の MTP の実行器もこの形を前提にする（VSTest の実行器は、xunit v3 がテストを別のプロセスで走らせるので変異が効かない）。
- 書き方：絞り込みは VSTest の書式の `--filter` のまま（xunit v3 が MTP でも受ける。`RegenerationRequest.Command` が組む再生成のコマンドも同じ）。VSTest だけのオプション（`--logger`・`--settings`・`--collect`）は MTP の `dotnet test` が受けず、終了コード 5 でテストを 1 件も流さずに止まる。コンソールの詳細は `--output detailed`、TRX は `--report-trx --report-trx-filename <名前>`（Microsoft.Testing.Extensions.TrxReport）、カバレッジは coverlet.MTP の `--coverlet --coverlet-output-format cobertura`。
- 流れたテストが 0 件なら MTP は終了コード 8 で失敗にする（スキップは流れた数に入る）。ワークフロー・スクリプトの `dotnet test` はどれも 0 件にならない絞り込みだけを使い、0 件を許す `--ignore-exit-code 8` は付けない（0 件は絞り込みの誤り）。
- ワークフローは最上位の env に `TESTINGPLATFORM_TELEMETRY_OPTOUT: "1"` を持つ（MTP は既定で利用状況を送る。`dotnet stryker` も中で MTP のテストを流すので同じ）。
- CI の Windows のテストは 3 つのジョブに分ける：build-and-test が QuickER.Tests を（全体のビルドの後・`--no-build`）、integration-tests-windows-sync と integration-tests-windows-rest が Integration を（どちらも Integration の csproj だけをビルドした後・`--no-build`）並走で流す。1 つのジョブで `QuickER.slnx` を流すと 2 つのプロジェクトが同時に始まって 4 コアを取り合い、遅いランナーではジョブの上限 30 分に収まらなかった（2026-11-21）。Integration を 1 つのジョブにしても、遅いランナーでテストの段が 27 分で打ち切られた（2026-11-22・4,300 件中 4,049 件）ので、さらに 2 つに分けた。
  - Integration は QuickER.Tests を参照せず（共有の部品はソースを Compile のリンクで取り込む）、ほかのプロジェクトの出力も読まない（`QuickER.slnx` はリポジトリの根を探す目印に使うだけ）ので、Integration だけのビルドで流せる。`-TestsOnly` の手順は build-and-test の全体のビルドに入る Integration を使う。
  - 2 つのジョブの絞り込みは同じ 1 つの項の肯定と否定（`FullyQualifiedName~QuickER.Tests.Integration.GeneratedRuntime.Sync` とその `!~`）で、どのテストもちょうど 1 回流れる。テストのクラス・名前空間の名前が変わっても抜けも重なりも出ず、崩れるのは 2 つのジョブの釣り合いだけ。式を変えるときは両方を同時に変える。行列（matrix）にしないのは、ガードが 2 つの式をジョブの本体から読むため。
  - 見込み（2026-11-21〜22 の TRX の和から。ジョブ＝準備＋Integration だけのビルド＋テスト＋保存。テストの段＝和 ÷ 実効の並列度 3.6 か、いちばん長いクラスの直列のどちらか長い方。遅いランナーはテストの時間の和が速いランナーの約 3 倍）：

    | ジョブ | 速いランナー | 遅いランナー（約 3 倍） |
    |---|---|---|
    | integration-tests-windows-sync（肯定） | 約 8.5 分（テスト 5.7 分） | 約 20.5 分（ビルド 3 分＋テスト 17 分） |
    | integration-tests-windows-rest（否定） | 約 8 分（BackendParityRuntimeTests の直列 5.2 分が下限） | 約 19〜22.5 分（BackendParityRuntimeTests の直列 15.6〜19.1 分が下限） |

  - 否定側はクラスの中が直列の BackendParityRuntimeTests の 1 クラスで決まる。BackendParityRuntimeTests の直列が遅いランナーの換算（速いランナーの時間の 3 倍）で 20 分を超えたら、絞り込みでなく Theory を 2 つのクラスに分ける。Integration の 1 つのジョブが 30 分に近づいたら、もう 1 つ分けるか、Windows で流す集合の線引きを検討する。
- CI の ubuntu の Integration（実 DB・厳格モード）も、integration-tests-linux-sync と integration-tests-linux-rest の 2 つのジョブに分け、どちらも Integration の csproj だけをビルドした後に `--no-build` で並走させる。1 つのジョブでは 23〜27 分かかり、30 分を超えた回があった（2026-12-15）。テストの段は 4 つの枠がほぼ埋まった形（ジョブの 4 回のログで、テストの時間の和 ÷ 幅が 3.84〜3.93）で、時間は和で決まる。
  - 絞り込みは `FullyQualifiedName~.Sync` とその `!~`（名前空間・型・メソッドのどれかの名前が Sync で始まるテスト＝双方向同期の GeneratedRuntime の Sync で始まる型・同期計画の総当たりの Dialects.SyncPlanFuzz の名前空間・Sync で始まるメソッド）。`~` は大文字小文字を区別しないので、ドットを付けずに `Sync` と書くと Async で終わるメソッドまで当たる。Windows と同じ項にしないのは、実 DB の時間の大きい同期計画の総当たりを同期の側へ寄せないと、否定の側が 15〜16 分残って釣り合わないため。式を変えるときは両方を同時に変える。
  - 同期の側へは、Windows では否定の側に入るクラスが移る（Dialects.SyncPlanFuzz の名前空間の全部・`EngineFingerprintDriftTests` と `MatrixAxisGuardTests` の Sync で始まるメソッド・`OracleSqlPlusScriptIntegrationTests` の 1 つのメソッド）。どれも結果を同じプロセスのほかのテストと共有しない（静的な表は読むだけ・照合と網羅の計数は 1 つのテストのメソッドの中で閉じる・同期のモデルの直結の結果の使い回し `SyncModelDirectRuns` を使うのは同期の側のクラスだけ・アセンブリのフィクスチャは SQLite の一時フォルダの片付けだけ）ので、クラスやメソッドが分け目をまたいでよい。ほかのテストの結果を同じプロセスで集めるテストを足すときは、集める側と集められる側を同じ側に置く。
  - どちらのジョブもすべての種類のコンテナを起動しうる（同期の側にも Oracle・MySQL・PostgreSQL の同期計画の総当たりがある）。コレクションの始める順は `ContainerCollectionOrderer` のままで、そのジョブに無いコレクションは飛ばされる。
  - 見込み（2026-12 の main の push のログのテストの時間から、テストの段＝和 ÷ 3.9 か最長のコンテナのコレクションの直列の長い方、ジョブ＝それに準備・ビルド・起動の約 3.5 分を足したもの）：遅かった回（9302ec05・1 ジョブで 26 分 57 秒）で同期の側が約 15.0 分・否定の側が約 15.3 分、a14fbf2d（26 分 9 秒）で約 15.7 分・約 14.9 分。CI のランナーのばらつきがあるので、push の後の 3 回以上のジョブの時間で確かめる。1 つのジョブが 30 分に近づいたら、項を変えるか 3 つに分ける。
  - どのジョブも TRX を書き（`--report-trx --results-directory "${{ runner.temp }}/test-results"`）、`if: always()` の成果物（build-and-test-trx・integration-tests-windows-sync-trx・integration-tests-windows-rest-trx・integration-tests-linux-sync-trx・integration-tests-linux-rest-trx）に 14 日残す。MTP のコンソールは表示名だけなので、テストのクラスごとの時間は TRX の完全修飾名で読む（Integration の方言の派生は表示名が同じなので、コンソールからはクラスへ戻せない）。TRX のファイル名は指定しない（アセンブリ名_TFM_アーキテクチャ.trx）。
  - ガード：`WorkflowGuardTests.TestStep_KeepsTestResultsAsArtifacts`（ジョブごとの行）・`WorkflowGuardTests.WindowsTestStep_PutsTempFilesOnRunnerTemp`（ジョブごとの行）・`WorkflowGuardTests.TestProjects_RunInWindowsJobsAndIntegrationAlsoOnStrictLinux`（テストのプロジェクトは照合の行 `test-projects-run-on-mtp` と同じ関数で集め、Windows の全件のテストの手順が流すプロジェクトに Integration の裏返しの対を 1 回と数えて足し、多重集合で比べる＝足りない・2 回流す・`QuickER.slnx` に戻す、のどれでも赤。Windows と ubuntu のそれぞれで、Integration を絞り込みつきで流すのが 2 つのジョブで 1 つずつであること・2 つの式が同じ項の肯定と否定であること〔片方の項を変える・`!~` を `~` にする・片方のジョブを消す、のどれでも赤〕・2 つのジョブがビルドの後に `--no-build` で流すこと〔同じ関数 `AssertIntegrationSplit`〕、build-and-test が Integration を流さないこと・ubuntu に絞り込みの無い Integration の手順が無いこと・ubuntu の 2 つのジョブがどちらも `QUICKER_REQUIRE_DOCKER: "1"` で流すこと・成果物の名前が重ならないことも見る）・`WorkflowGuardTests.SampleSteps_DoNotRebuild`（ジョブごとのビルドは build-and-test の `QuickER.slnx` と、Integration の 4 つのジョブの Integration の 1 回ずつ）。
- ガード：`ParityTests`（行 `test-projects-run-on-mtp`・`workflow-test-commands-use-mtp-options`・`workflow-test-telemetry-opt-out`）・`parity:test-projects-run-on-mtp`・`parity:workflow-test-commands-use-mtp-options`・`parity:workflow-test-telemetry-opt-out`。3 行とも一時的に壊して赤になることを確かめた（Integration の `UseMicrosoftTestingPlatformRunner` を false・ci.yml に `--logger`・env の消去）。

## 夜間の深い実行

- `.github/workflows/nightly.yml`：トリガーは schedule の `0 18 * * *`（日本時間 3:00）と workflow_dispatch だけ。`permissions: contents: read`。前の実行は取り消さずに待つ。
  - 3 ジョブとも `timeout-minutes: 60`。ubuntu の 2 つ（integration-nightly-dsl・integration-nightly-rest）が `QuickER.Tests.Integration`（厳格モード）を、windows の unit-nightly が `QuickER.Tests`（TEMP / TMP はランナーの一時領域）を、`QUICKER_ENGINE_PROFILE=nightly` で流す。絞り込みは unit-nightly が `NightlyEngine=true`、Integration の 2 つが `NightlyEngine=true&FullyQualifiedName~NamedQueryDslConditionFuzz` とその裏返し（`!~`）で、どのテストもちょうど 1 回流れる。式を変えるときは両方を同時に変える（2 つの式は 1 つの項からテストの側で組み立てて照合する）。
  - アクションは ci.yml か release.yml と同じ commit SHA で固定する。
  - schedule は既定のブランチでだけ動き、リポジトリに 60 日間活動が無いと GitHub が止める。
  - 普段の CI（ci.yml）は変えない。
- テストの結果は TRX で残す：どのジョブのテストの手順も、コンソールの詳細（`--output detailed`）に加えて `--report-trx --report-trx-filename <ジョブ名>.trx`（MTP の TrxReport 拡張。テストの出力は各結果の StdOut に入り、VSTest の logger の TRX と同じ形。xunit の `--report-xunit-trx` は出力を TextMessages に分けて書くので使わない）と `--results-directory "${{ runner.temp }}/nightly-results"` を持つ。続く `if: always()` の `actions/upload-artifact` が、ジョブごとに別の名前（`integration-nightly-dsl-trx` / `integration-nightly-rest-trx` / `unit-nightly-trx`）で `retention-days: 14` の成果物として保存する（失敗した夜にも残す）。
  - コンソールのログに出ないテストの出力（`ITestOutputHelper` に書く網羅の要約・夜間なら埋まる組・種の数の警告）と、方言の派生ごとの時間（同期計画の総当たり・名前の DDL の往復の派生は同じ表示名なので、TRX のクラス名で見分ける）はこれで読む。
  - ガード：`WorkflowGuardTests.Nightly_JobsKeepTestResultsAsArtifacts`（TRX とコンソールの引数・結果のフォルダ・保存の手順が 1 つ・`if: always()`・path・保持日数・名前の重複なし）と `ParityTests`（行 `nightly-actions-pinned-like-other-workflows`）。
- 夜間の種の数は各エンジンの `SeedSettings` の第 3 引数（`NightlyCount`＝普段の数以上・普段の種を先頭に含む）に置く。ここに表は持たない。
- 時間の予算：3 ジョブとも 50 分未満を目安にし、`timeout-minutes: 60` は上げずに仕事を減らすか並べ方を変える。
  - unit-nightly は `DslConditionFuzzTests` がほぼ全部の時間を占める。種の段の族の単位を間引く（「簡易 DSL の総当たり」）。
  - Integration の夜間は、1 つのジョブでは 53.5 分（2026-11-22・テストの段 50.6 分）と目安を超えたので、簡易 DSL の総当たり（4 クラス）とそれ以外の 2 つのジョブに分けた。分けた後の 3 夜の実測（2026-11-24・25・ea3fe701。段＝TRX の最初の開始から最後の終了まで・ジョブ＝段＋準備とビルド約 3 分。2 回目は速いランナーで、ほかの夜の約 0.65 倍）：
    - unit-nightly：段 40.0・38.6・22.7 分（ジョブ 44.1・42.8・25.5 分）。DslConditionFuzzTests が 36.7・35.3・20.7 分。
    - integration-nightly-dsl：段 23.5・15.3・21.8 分（ジョブ 26.3・18.1・24.3 分）。4 方言のクラスが別々のコンテナのコレクションで 4 枠に同時に入り（0〜1 分で始まる）、PostgreSQL（23.4・15.3・21.5 分）と、0.3〜1.0 分遅れて始まる Oracle（22.5・15.1・20.8 分）が終わりを決める。
    - integration-nightly-rest：段 21.1・13.1・20.8 分（ジョブ 24.1・16.0・23.7 分）・テストの時間の和 76.4・48.9・75.2 分。遅い夜のコレクションの直列は SQL Server 18.1 分（うち SyncSupportRemoteAdoSqlServerRuntimeTests 12.6 分）・SQL Server の 2 つ目 15.2 分・MySQL 8.9 分・Oracle 6.4 分。段の終わりは後ろへ回ったコンテナでない BackendParityRuntimeTests（7.2 分）が決め、和 ÷ 4 との差は約 2 分。
    - 3 夜の後に rest の夜間の種を増やした（同期のモデルの転送 100＋広い世界 20 → 200＋40・直結のエンジンの端末 400＋80 → 1200＋240・小さい塊の組 60 → 240・Oracle の同期計画の総当たり 120 → 300）。増やした後の 4 夜の実測（2026-11-26・27・28・28 の 2 回目。run 45737451130・45923358909〔種 555 で赤＝区切り e で直した〕・46092133274・46201734044。3・4 回目は 1・2 回目より約 1.2 倍遅いランナー）：
      - integration-nightly-rest：段 24.1・24.4・29.9・28.5 分（ジョブ 27.3・27.5・33.1・31.8 分）・テストの時間の和 89.9・89.6・109.3・106.4 分。コレクションの直列は SQL Server 24.0・23.3・27.0・28.5 分（うち SyncSupportRemoteAdoSqlServerRuntimeTests 18.9・18.0・21.1・22.2 分）・SQL Server の 2 つ目 18.0・17.6・21.6・21.4 分・Oracle の同期計画の総当たり 5.6・5.5・8.1・6.0 分。段の終わりは SQL Server のコレクション（SyncSupportRemoteAdoSqlServerRuntimeTests）が決め、和 ÷ 4 との差は 1〜3 分。
      - 増やす前の見込み（遅い夜で段 約 29〜30 分・ジョブ約 33 分・和 約 98 分・SQL Server の直列 約 23.3 分・Oracle 約 12.7 分）に比べ、遅い夜の段とジョブは見込みどおり、和は約 10 分・SQL Server の直列は約 4〜5 分長く、Oracle は見込みの約半分だった。速いランナーの夜の段（24 分）は見込みの換算（約 20 分）より長い。
      - 同じ 4 夜の unit-nightly のジョブ 34.3・43.1・35.2・34.9 分・integration-nightly-dsl のジョブ 25.0・19.8・23.6・17.7 分（どれも目安の 50 分の内）。
  - しきい値：integration-nightly-rest のテストの段（TRX の最初の開始から最後の終了まで）が速いランナーの換算（遅いランナーの値は 1.5 で割る）で 40 分を超えたら、SyncSupportRemoteAdoSqlServerRuntimeTests を 2 つのクラスに分ける。Integration の夜間の 1 つのジョブが 50 分に近づいたら、もう 1 つ分けるか、夜間に流す集合の線引きを検討する。
  - Integration の夜間の各ジョブは xunit が同時に流すコレクションの数（`maxParallelThreads`＝CPU の数・CI は 4）で詰め方が決まる。xunit v3 の既定（Collections・Conservative）は、コレクションが枠を取ってから最後のテストが終わるまで枠を持ち、枠を待つコレクションをコレクションの順の宣言の順に並べる。
  - `ContainerCollectionOrderer`（Integration の直下・`[assembly: TestCollectionOrderer]`）が、コンテナのコレクションを夜間の実測の長い順（1 つのジョブだった頃の値で SQL Server・Oracle・MySQL・SQL Server の 2 つ目・SQL Server の簡易 DSL・PostgreSQL・PostGIS）に先頭へ置き、残りは xunit の既定の順のまま。2 つのジョブに分けた後は、どちらのジョブも先頭の 4 つのコレクションが同時に始まり、順で終わりが変わらないので、順はそのままにしている（3 夜の実測で、どちらのジョブも先頭の 4 つが 0〜1 分で始まった。種を増やした後も、rest で長い 2 つの SQL Server のコレクションは先頭の 4 つに入る）。既定の順だけだと、コンテナ 1 つで直列に流れる SQL Server のコレクションが後ろに並んだとき、それがジョブの終わりを決める。普段の CI と手元の Integration も同じ順で流れる。
  - SQL Server のテストは 2 つのコレクション（`SqlServerContainerCollection`・`SqlServerSecondContainerCollection`）に、測った時間で分けて別々のコンテナで流す（普段の時間を釣り合わせ、夜間に重い実 SQL Server の同期のモデルと HTTP 越しの実 SQL Server を別々に置く。中身は `SqlServerSecondContainerCollection` の remarks）。1 つのコレクションだった間は、開発機の Docker の部分で SQL Server だけが 15 分直列に流れ（ほかは 5.5 分で終わる）、夜間は SQL Server だけで 49 分だった（2026-11-21 の測定）。分けた後の夜間の 3 夜（2026-11-24・25）は、`SqlServerContainerCollection` が 12.5〜18.1 分・`SqlServerSecondContainerCollection` が 10.1〜15.2 分。CI は同時に 4 コレクションまで（4 vCPU）なので、分けた後の夜間は仕事の総量を 4 枠に詰めた下限で止まる。
  - SQL Server のコンテナはどれも `MSSQL_MEMORY_LIMIT_MB=2048`（Linux 版の最小）で起動する（`SqlServerContainerFixture`）。付けないと SQL Server は VM の 80% までを使ってよく、SQL Server のコンテナが 3 つ同時に動く最初の数分に開発機の WSL2 の VM（上限 10 GB）を取り合う。
  - コンテナのコレクション（`CollectionDefinition` を持ち `ICollectionFixture` を実装するクラス）を足したら `ContainerCollectionOrderer.Order` に載せる。ガード：`parity:integration-container-collections-ordered`（載せ漏れ・コンテナのコレクションでない型・重複を名指しする。mutation 実証済み）。
- 選び漏れを防ぐ：`SeedSource.Resolve` は、プロセスの環境変数で種を決めるとき、いま走っているテストが `[Trait("NightlyEngine", "true")]`（夜間に流す）か `"false"`（種を使うが夜間に流さない・理由のコメントを添える）の**ちょうど一方**を宣言していなければ、テストの名前と直し方を書いた `XunitException` で赤にする（`NightlyEngineTrait`。テストの外と、環境の読み取りを差し替えた呼び出しでは検査しない）。
  - どのテストが種を使うかを人が一覧で持たないので、補助を経由する使い方も拾える。種の指紋のドリフトテストを別のカルチャで流し直す `CultureInvariantGenerationTests.DriftTests_PassUnderCulture` の付け忘れも、これで見つかった（`"false"` と理由を付けた）。
- 網羅しない組の夜間の扱い：`CoverageReport.AssertGaps` は、夜間の既定の種の数では「一覧にあるのに網羅した組」を赤にせず、「夜間なら埋まる組」としてテストの出力へ書く（普段の既定の種の数では欠けるので一覧に残す）。一覧に無い欠けは夜間でも赤。
- 既知の失敗の夜間の扱い：乱数の項目の `KnownReproduction` で、夜間に見つけた失敗は `NightlySeeds` で載せる（普段の CI では「起きない」を数えない）。
  夜間の実行で見つけた同期計画の総当たりの失敗は `SyncPlanFuzzKnownFailures` に載せる（中身はその一覧のコメント）。
- 同期計画の総当たりの表明 1b（失敗の後に制約が消えていない）の規則 1〜5（`SyncPlanFuzzRunner.FailedSyncConstraintLosses`）、注 `warned-alter-foreign-key-exempt:{own-failure|collateral}`、違反の文の `(rule n; warned=…; dropped-before-failure=…)`、規則を固定する `SyncPlanFuzzOracleTests`（DB なし・1 規則 1 行の表）は `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「表明 1b の規則」を参照する。
  1 種の処理の予期しない例外を `seed threw:` として記録して次の種へ進める `SyncPlanFuzzRunner.RunGuardedAsync`（例外でテストごと止まると、それより前の種の違反が隠れる。取り消しは止める）も `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「1 種の例外」を参照する。
- 同期計画の総当たりは、必須の形の表明と網羅しない組の照合を普段の既定の種の数が 50 以上の方言で行う（5 方言とも 50 以上。普段の種に出ない形は形の種で足す。`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「照合のまとめ方」）。必須の形の表明は、流す種の数が普段の既定の数以上のときだけ行う（夜間の数は既定以上なので表明する。網も同じ）。既知の失敗の照合と必須の形の表明は両方を集めて 1 つの失敗にする（どちらかの赤がもう一方を隠さない）。失敗した種の警告の内訳と「失敗を予告しない種類の警告しか無いのに失敗した種」は出力する（測るだけ）。
- ガード：`SeedSourceTests`（目印の判定と `Resolve` の検査）・`KnownFailureSetTests.NightlyOnlyRandomEntry_NotObservedOnlyAtNightlyDefaultCount`・`CoverageCounterTests` の夜間の 4 件・`SyncPlanFuzzRunnerGuardTests`（Integration・Docker 不要）・`WorkflowGuardTests` の `Nightly_*` 6 件・`ParityTests`（行 `nightly-actions-pinned-like-other-workflows`・`nightly-jobs`・`nightly-job-test-commands`・`nightly-job-engine-profile`）・`parity:nightly-jobs`・`parity:nightly-job-test-commands`・`parity:nightly-job-engine-profile`。`SchemaNamesTests` の目印の付け忘れも `SeedSource` が拾う。mutation 実証済み。

## 変異テスト（Stryker.NET）

- 道具は dotnet-stryker（版は `.config/dotnet-tools.json`。`dotnet tool restore` で入れる）。設定は `stryker/` の範囲ごとの JSON：Model の 3 本（毎日：`model-constraint-names.json`・`model-entity.json`・`model-rest.json`）・Provider の 10 本（週 1 回：`provider-sync-selection.json`・`provider-sync-selection-rules.json`・`provider-sync-steps.json`・`provider-diff-service.json`・`provider-diff-rest.json`・`provider-rebuild-detector.json`・`provider-rest-sql.json`・`provider-rest-main.json`・`provider-sql-type-text.json`・`provider-type-token.json`）・CodeGen のエスケープ（週 1 回：`codegen-escapes.json`）・休止中の 3 本（CodeGen の `codegen-diagnostics.json`・`codegen-queries.json`・`codegen-rest.json`）。CodeGen の 4 本は下の「CodeGen の範囲」。
  - 起動は `scripts/run-mutation.ps1` の 1 か所だけ（mutation.yml も手元の実行も呼ぶ。例：`./scripts/run-mutation.ps1 -Target model-rest -OutputDirectory <結果のフォルダ> -Concurrency 8`）。Stryker は設定の `solution` を読まず、渡したソリューションの中のパスが `../` で始まるとテストを 0 件と数えて止まる（絶対パスやルートからの相対パスなら 14,559 件を見つける。2026-11 に 1 つずつ戻して切り分けた）。そこでスクリプトが範囲のテストだけのソリューションの先頭の `../` を外した写し `QuickER.TestsOnly.stryker.slnx` をルートに作り、ルートで `dotnet stryker -f stryker/<範囲>.json -s <写し> -O <結果> -c <並列度> --skip-version-check -L` を呼び、成否に依らず写しを消し、Stryker の失敗を終了コードで伝える（`pwsh -File` はネイティブコマンドの非 0 を終了コードにしない）。
    - 写しをルートに残すと、ルートで引数なしの `dotnet build` / `dotnet test` が MSB1011（ソリューションが 2 つ）で止まる。だから写しを正本にせず、`.gitignore` にも入れる。手元で Stryker を途中で強制停止すると、スクリプトの finally が走らずに写しが残るので、止めたら `QuickER.TestsOnly.stryker.slnx` を手で消す（CI の時間切れでも残るが、ランナーごと捨てるので害は無い）。並列度は既定値を持たせない（ホストのランナーと手元で適した値が違う）。
    - 範囲ごとのソリューションと環境変数は、スクリプトの表 `$targetSettings` の 1 か所だけが持つ（ワークフローには書かない）。表に無い範囲は `stryker/QuickER.TestsOnly.slnx` で環境をそのまま流す。表の変数は Stryker を呼ぶ間だけ立て（外し）、終わったら成否に依らず元へ戻す。範囲・ソリューション・立てた変数・外した変数を結果のフォルダの `run-environment.json` に書く（要約が読む）。
    - Stryker の MTP の実行器は、テストのサーバー（テストのプロジェクトの exe）が接続して来るのを固定の 30 秒だけ待つ（配布物の `AssemblyTestServer.StartAsync` の定数。待つ時間を変える設定・環境変数は無い）。間に合わないと、テストのサーバーを起動できなかったとしてテストの発見に失敗し、Stryker は止まる（ホストのランナーで間欠に起きる。2026-11-17〜20 の 12 本で 1 本）。そこでスクリプトは、Stryker が失敗し、かつ、その 1 回の呼び出しが結果のフォルダの `logs/*.txt`（`-L` のログ。要約が読む範囲と同じ）にテストのサーバーを起動できなかった行（`Failed to start test server for` を含む行。5.2.0 は `Failed to discover tests in` の ERR の行の次に、例外の行 `System.InvalidOperationException: Failed to start test server for <テストの dll>` を書く。2026-12-14 に起動を 40 秒遅らせて手元で起こして確かめた）を足したときだけ、同じ引数・同じ環境（写しと表の変数はそのまま）でもう 1 回だけ呼ぶ。
      - その行を足していない失敗（初回のテストの失敗・ビルドの失敗など）と 2 回目の失敗は、呼び直さずに失敗にする。呼び直しを広げると、初回のテストの失敗を 2 回流して赤になるのが数時間遅れ、回数の上限を外すと、毎回起動できない設定の誤りで回り続ける。
      - 判定はログのファイルで行い、Stryker の標準出力はパイプで読まない（読むと出力が pwsh 越しになり、CI のログの罫線の文字と手元の進み具合の表示が変わる）。ログは日付ごとのファイルに追記されるので、行があるかでなく、呼び出しの前後の行の数を比べる（同じフォルダへの前の実行の行で、別の失敗を呼び直さない）。
      - 呼び直す前に警告を 1 行出し、回数を `run-environment.json` の `testServerStartRetries` に書く（成否に依らず。2 回目も失敗した夜は要約の手順が流れないので、ジョブのログの警告と成果物の記録に残る）。テストのサーバーを起動できずに止まった呼び出しは変異を作る前に止まるので、同じログのファイルに残っても要約の Safe Mode・Dubious の数は変わらない。`-TestsOnly` は Stryker を呼ばないので、呼び直さない。
  - テストだけのソリューション `stryker/QuickER.TestsOnly.slnx` は src の全プロジェクトと QuickER.Tests・偽の app-server を持つ（Stryker は変異させるプロジェクトをソリューションから探す。QuickER.Tests は Model などを推移的にしか参照しない）。2 本目の `stryker/QuickER.TestsWithIntegration.slnx` はそれに Integration を足したもので、表が同期の計画の 2 つの範囲に使う（下の「同期の計画の範囲」）。実行器は MTP（「MTP の実行器」）。
  - 上限（`additional-timeout`）は Model・Provider のどの範囲も 300 秒。Provider の計装の下で最も重いカバレッジの取得は `DslConditionFuzzTests` の 1 件 54 秒（手元。CI はおよそ 3 倍）で、300 秒で取得の時間切れは出ない（2026-11-09 の実測 4 本で 0）。取得で時間切れになったテストはカバレッジが取れずに全部の変異に足される（Dubious）ので、上限は取得の最も重いテストより長くし、時間切れそのものを出さない（Model も Provider と同じ値にそろえる）。
  - 結果は報告するだけ：どの設定も `thresholds.break` が 0（点数では赤にしない）で、`break-on-initial-test-failure` が true（初回のテストの失敗では止める＝Stryker が動かなかったときだけ赤）。
  - 除外は `ArgumentNullException.ThrowIfNull` と例外のコンストラクターの引数（`ignore-methods` の `*.ThrowIfNull`・`*Exception.ctor`）だけ。
  - `mutate` はファイル単位（`**/` で始まる後ろの一致と、`!` を付けたファイル単位の除外）だけで書く。文字の範囲（`{a..b}`）は使わない：Stryker 5 は全部の変異をまとめてコンパイルしてから範囲で印を付けるので、範囲ではコンパイルの失敗（Safe Mode）を避けられず、位置はソースが動くと黙ってずれる。
- Safe Mode：変異が CS0165（未代入の変数の使用）になると、エラーの位置が変異の外（変数を読む所）なので Stryker はどの変異のせいか特定できず、そのメソッドの変異を全部 CompileError にして外す（ログの「Safe Mode! … in {メソッド}」）。設定では外せない（上の理由）。
  - 当たる形：早く抜ける if（本体が跳び＝`continue;`・`break;`・値を返さない `return;`・`throw` で終わる）の条件で宣言した変数を if の後ろで使うもの。Stryker が跳びを消す変異で、条件が真のまま後ろへ進む。
    - `||` の 2 つ目以降の項の `out var`：評価されないことがある。1 つ目の項の `out` は呼び出しが必ず評価されるので当たらない。
    - パターンの変数（単独の `if (x is not { } v) { continue; }` を含む）：条件が偽のときだけ代入される。
    - 枝で代入する変数：if より前で初期化子なしに宣言した変数を if / else if の鎖の跳びで終わらない枝で代入し、鎖の最後の else が跳びで抜けて、鎖の後ろで読むもの（`RefusableChangeNaming.Constraints` で 62 件のうち 56 件が外れた）。else の跳びを消すと、どの枝も代入しないまま後ろへ進む。
    - 宣言を含む条件の式そのもの（`||` と `&&` の入れ替え・`!` の削除・三項）は変異せず、値を返す `return x;` は消さないので、どちらも当たらない。肯定形の then の中で使う変数も当たらない。
  - 書き方：項ごとに早く抜ける if に分けて、`out` の呼び出しを各 if の 1 つ目の項にする（評価の順は変わらない）。パターンの変数は、初期化子つきの変数へ取って null で判定する（`var v = F(); if (v is null) { continue; }`。null 許容の構造体は判定の後に `.Value` で取り出す。Stryker のコンパイルでは警告はエラーにならない）。抜けるときに跳び以外の処理がある if は、肯定形の then で使う（`if (A(out var x) && B(out var y)) { 使う } else { 抜けるときの処理 }`）。宣言だけして if / else の枝で代入する変数は、最後の枝の跳びを消すと未代入になるので、跳びを鎖の先頭の早抜けにして変数を宣言で初期化する（`RefusableChangeNaming.Constraints`＝2 つの枝の範囲を 1 つの式にまとめた）か、跳びを入れ子の if の中に置き、その後で代入する（`CSharpGenerationModelBuilder.PlanQueryMethod`）。
  - いまの範囲の 8 プロジェクト（Model・Provider と 5 方言・CodeGen.CSharp）で当たるメソッドは 0（枝で代入する変数の形を規則へ足したときに `RefusableChangeNaming.Constraints` を直した。2026-11-22）。外れたメソッドと数は夜間の要約に毎回出す（「要約」）。
  - ガード：`SourceRuleTests` の規則 `mutation-safe-mode-jump-guards`（範囲は上の 8 プロジェクト・既知の一覧は空・見つける形は `Guards/Finders/SafeModeJumpGuards`。自己検査の行 `mutation-safe-mode-jump-guards-forms`・`mutation-safe-mode-jump-guards-inactive-branch`）。読みの限界：変数の読みと代入は名前の一致で見る。宣言と if の間の代入は確実に代入するかを問わず外し、跳びで終わる枝の中の入れ子の if の跳びと別のブロックの読みは見ないので、拾わない形は要約の Safe Mode の行で見る。mutation 実証済み（書き直しを戻すとメソッドを名指しして赤）。
- テストの静的な状態：Stryker 5 の MTP の実行器はテストサーバーのプロセスを変異ごとに作り直さない（作り直すのは時間切れの後だけ）。テストの表の静的な初期化が製品のコードを走らせると、そのプロセスで最初に表を触ったときの変異の下の値か型の初期化の失敗が、プロセスの寿命のあいだ残る。
  - 起きること：後の変異でその表を触るテスト（網羅の照合・ドリフト・登録簿のテスト）が変異と関係なく落ちて偽の Killed になり、毒の入った表の Theory の行は発見の段で列挙できずに消えて流れない（偽の Survived の側）。どの実行器のどの変異の下で最初に触るかで決まるので、点数が回ごとに動く。model-constraint-names の 97.18 → 95.07 → 95.77（2026-11-29〜12-01・ソースは同じ）は、形式の往復の規則の行（C# の生成物を入力に作っていた）と方言の DDL の表（製品の関数で期待を組んでいた）の毒で、Model の 3 本とも同じ毒がテストサーバーのログに出ていた。
  - 規則：テストの型の静的な初期化で、変異させる範囲（休止中でない stryker の設定の project）の振る舞いを走らせない。製品の関数で作る入力・期待は、行を流すときに組む（方言の DDL の表の期待・形式の往復の生成物の入力）か、同じ値を値で書く（ツールのシナリオ・生成の構成・同期の期待の名前。行の API が組み立てのときに期待を評価するもの）。コンストラクタ・getter・setter・record の生成メンバー（表の図の POCO）は数えない。網羅の照合のテストを Stryker の下で外す案は、原因が残る（最初に表を触ったテストに偽の結果が移る）うえに、網羅の欠けを殺す力を落とすので採らない。
  - 残る変異の読み方（殺す力）：行を流すときに組む形にした期待のうち、製品の関数で名前を求める行（方言の DDL の表の長い既定名の行など）は、変異の下では期待も一緒に変わるので、その変異を殺せない（毒は消えたが殺す力は前と同じ）。値で書いた表は殺せる。
  - ガード：`StaticInitializationTests`（このアセンブリの静的な初期化を持つ型を全部、新しい collectible な読み込みの文脈に読み直して初期化し、その間に JIT された変異させる範囲の振る舞いが理由つきの既知の一覧〔いまは空〕と一致する。自己検査の行は証人の型 2 つ＝製品の関数を呼ぶ型を見つけ、POCO を組むだけの型を数えない）・`StaticInitializationIntegrationTests`（Integration の型）・`parity:mutation-static-initialization-scope-matches-stryker`（数える範囲 `StaticInitializationProbe.MutatedAssemblies` が休止中でない設定の project と同じ）。探針は最適化なし（Debug）のビルドでだけ使える（インライン化されたメソッドは JIT されないので、最適化つきなら断る）。そこで変異させる範囲のアセンブリが最適化つき（Release＝release.yml のビルドとテスト）なら、ガードは子のプロセスを起動する前に理由つきで飛ばす（`StaticInitializationProbe.SkipReason`。親の判定は変異させる範囲のアセンブリだけを見て、子の中の判定は読み直した製品の QuickER.* を全部見る広い守りとして残す）。ガードが流れるのは構成を指定しない普段の CI（Debug）で、ci.yml の dotnet のビルド・テスト・実行が構成を指定しないことは `WorkflowGuardTests.Ci_DotnetCommandsUseDefaultConfiguration` が固定する。全部の型の初期化は子のプロセス（テストのアセンブリを入口のテストだけに絞って起動する）で走らせる（型の初期化には WPF・窓・キーの状態を変えるものがあり、同じプロセスで走らせると窓のアクティブを見る GUI のテストがまとめて落ちた）。子のプロセスが起動できない・時間切れ・結果を書かないときは赤になる。テストのアセンブリの隣の製品の QuickER.* のどれかが Stryker の計装を持つとき（変異テストの初回の実行と変異ごとの実行）は飛ばす（`StaticInitializationProbe.InstrumentedProduct`。ファイルのメタデータだけを読み、アセンブリを読み込まない＝使わない製品のアセンブリをテストのプロセスへ入れず、deps.json に無い古いファイルでも落ちない。子のプロセスが計装と Stryker の環境を受け継いでカバレッジの中継を壊し、そのテストのサーバーの後のテストがどれも時間切れになる。表の作りは変異に依らない）。計装を見るのは変異させる範囲に限らない（Stryker は範囲の project だけを計装するので、名指しで休止中の範囲を流すと、その project だけが計装を持つ）。ガード：`StaticInitializationTests.InstrumentedProduct_FindsAnyInstrumentedProduct`（計装を模したアセンブリを一時フォルダへ書いた行。範囲の外の CodeGen の計装を見つけ、テストのアセンブリ・製品でないアセンブリ・計装の無い製品・PE でない製品の名前のファイルは数えない）。mutation 実証済み（方言の DDL の表の期待・形式の往復の生成物の入力を組み立てのときに作る形へ戻す・同期の期待の名前を製品の関数で求める形へ戻す・範囲から Provider を外す、のどれも赤）。
  - 範囲を広げる手順：休止中の範囲を再開して休止の一覧から外すと、照合の行が `StaticInitializationProbe.MutatedAssemblies` にその project を足せと赤にする。足すと、ガードがいま数えない表を名指しするので、同じ形で直す（CodeGen のエスケープを再開したときは、生成の構成の行が API リファレンスのファイル名を、ツールのシナリオの行がクエリの診断の文を製品の関数で作っていたのを、行を流すときに組む形へ直した）。型のトークンの範囲では、方言の型の表は長さを要する種類を値の写し（`DialectTypeAxis.LengthKinds`）で選び、写しと製品の分類の一致は実行時の行 `DialectTypeTableTests.LengthKinds_MatchCanonicalTypeToken` が確かめる。
  - 要約：テストサーバーのログ（結果のフォルダの `logs/test-servers/*.log`）に出たテストの型の初期化の失敗を型ごとの回数で書く（0 が正常・報告だけ。投げずに違う値を持つ形はログに出ないので、普段の CI のガードが受け持つ）。
- 残る変異の読み方（Model の 3 範囲）：次の変異は Survived のまま残る。行を足して殺そうとしない。毎日の要約で、ここに挙げた変異を新しい空きと取り違えない。ここに無い Survived・NoCoverage は読みを書いていない（未仕分け）ので、要約に出たら空きの候補として読む。場所は行番号でなく、型とメンバーの名前で書く（行番号は変更のたびに動く）。
  - model-entity（`Column.cs`・`Entity.cs`）：
    - `Column.Name`・`Column.DataType`・`Entity.TableName` の初期値（`"NewColumn"`・`"int"`・`"NewTable"`）を空にする 3 件：等価。src で表・列を作る所（GUI の `MainViewModel.AddEntity`・`AddColumn`、ツールの 2 ホスト、DB 取込の 5 方言・DBML・Mermaid・Excel 定義書・C# リバースの取込、`Entity.Clone`・`Column.Clone`）は、どれも名前と型を明示で入れる。図ファイルの読込は `JsonStorageService` の作り方の表が、この 3 つを `null` にしたインスタンスから作り、欠けたキーを名指しで断る。初期値を読む経路は無い。Provider の `ColumnReorders.ResolveMovedColumnDefinition` の最後の落ち先（`new Column { Name = name }`）は、移す列が live か選んだ列の追加に必ずあるので届かない。絞った集合の外のテストでも殺せないことを 2026-12-14 に手元で確かめた。
  - model-constraint-names（`ConstraintNames.cs`）：
    - `ResolveForeignKeyNamesCore` の名前を持つリレーションの解決で、`IsDefault: false` を `true` にする変異：等価。`IsDefault` を読むのは `NameUnnamedForeignKeys` の 1 か所だけで、そこは保存された名前が空白か（`IsNullOrWhiteSpace`）と AND するので、名前を持つリレーションには `IsDefault` に依らず書かない。`ResolveForeignKeyNames` は読まない。
    - `ResolveForeignKeyNamesCore` の番号を足すときの子の列名の引き当てで、`FirstOrDefault` を `First` にする変異：等価。そこへ届くのは外部キーの判定（`DefinesForeignKey`）が真のときだけで、それは列ペアの子の列が全部子の表にあること（同じ述語）なので、`First` が投げる入力は届かない。
    - `UniqueForeignKeyCore` の番号の候補が尽きたときの例外の文言を空にする変異：文言は上限に当たったことを知らせる英語の固定文で仕様ではなく、照合すると単発の文言の表明になる（`UniqueForeignKey_StopsAtCandidateLimit` は例外の型と手前の番号を見る）。
    - 名前の無い形（null・空・空白だけ）の水準と、外部キーを作らない関係の種類（列ペアを持つ親・子の表が無い形を含む）の水準は `ConstraintNamesTests` の Theory が持ち、空の名前を名前なしとして扱う分岐と、親・子の表を引けない関係を飛ばす分岐の変異を直に殺す（2026-12 までは網羅の照合のテストが表の毒で偽に殺すだけで、回ごとに Killed と Survived を行き来した）。
  - model-rest：
    - `QueryDefinition.Name`・`QueryParameter.Name`・`ProjectionField.Name` の初期値（`"NewQuery"`・`"param"`・`"Field"`）を空にする 3 件：殺すテストが元から無い。絞りで落ちた覆うテストのクラス（`CultureInvariantGenerationTests` などの重い生成のテストを含む）を、変異を手で当てたビルドで流しても 1 件も落ちない（2026-12-10）。以前の CI の Timeout は重いテストの時間切れだった。
- 範囲の大きさ（Stryker が検査する数・2026-11）：Model 425・Provider の同期の計画の 3 本（選択の仕組みと規則 611／文 約 861。2026-12-19 と 2026-11-21 に数えた・下の「同期の計画は 3 本に割り」の項）／差分 489（static 25）／残り 547／型の 2 本 188（CanonicalTypeToken.cs〔static 26〕と、SqlTypeText.cs〔static 18〕・SchemaTableEntry.cs〔2〕・QueryParameterTypeResolver.cs〔1〕）・CodeGen のエスケープ 56（`GeneratedLiteralText` だけ。XmlDoc の名前のエスケープはビルダーの中のメソッドなので、ファイル単位では入れていない）・休止中の CodeGen の診断 270（2026-12-14 の Stryker.NET 5.2.0）・クエリの型の検査とエミッタ 404。方言のプロバイダ 5 本は 4,407 で、当面は入れない（1 本 739〜1,026 件で、下の固定の費用が方言ごとにかかる）。入れるなら 1 週に 1 方言ずつ回す。
  - 範囲の割り方（ファイル単位・CI の通るテストの延べと検査の時間で釣り合わせる。2026-11-15）：Model は `ConstraintNames.cs`／`Entity.cs`・`Column.cs`／残り（`**/*.cs` から前の 3 本を `!` で外す）。Provider は `SyncPlanner.cs` から分けた 7 ファイル（`SyncPlanner.cs`・`SyncPlanContext.cs`・`PlanFacts.cs`・`PlanIdentity.cs`・`ColumnReorders.cs`・`PlanSelection.cs`・`PostSyncDifferenceItems.cs`）と `Sync/Selection/` の選択の仕組みの 6 本／`Sync/Selection/` の除外の規則の表の 9 本（下の 3 つの規則を除く）／`Sync/` の残り（`Sync/Selection/` の `SelectionRules.AddColumnsRefusedByTableTypes.cs`・`SelectionRules.ChangesShiftingPositionalDependents.cs`・`SelectionRules.PrimaryKeyChangesOntoComputedColumns.cs` を含む）と `StepPlanner.cs`（同期の計画の 3 本。下の項。後から足した 3 つの規則と `Sync/Steps/ForeignKeyStepDefinitions.cs` は、選択の範囲に余裕が無い〔遅いランナーで約 4 時間半〕ので文の範囲に置いた）／`SchemaDiffService.cs`／差分の残りの 4 本（`SchemaSignature.cs`・`DiagramMergeReconciler.cs`・`NameMatching.cs`・`SchemaDiff.cs`）／`TableRebuildAttributeDetector.cs`／`CanonicalTypeToken.cs`／`SqlTypeText.cs`／残りの重い 6 本（`SqlComment.cs`・`SqlNameText.cs`・`DdlGeneratorBase.cs`・`DatabaseProviderRegistry.cs`・`SchemaTableEntry.cs`・`QueryParameterTypeResolver.cs`）／残り（`**/*.cs` からほかの範囲のファイルを `!` で外す）。
  - どの範囲も、変異させる project の手で書いたソースをちょうど 1 回ずつ覆う。漏れたファイルは夜間に一度も変異させず、2 つの範囲に入れたファイルは同じ変異を 2 回数えて要約が水増しになる。照合の行 `stryker-mutate-scopes-cover-each-file-once`（`StrykerMutateScope` の読みの和が project のソースと多重集合で一致する）。
    - `src/QuickER.Provider/Sync/` の手で書いたソースと、直下の同期の計画の入口と文脈（`SyncPlanner.cs`・`SyncPlanContext.cs`）は、どれも Integration を足したソリューションで流す範囲（起動スクリプトの表 `$targetSettings` の値の `Solution`。表に無い範囲はテストだけのソリューション）にだけ入る。同期の計画の変異を殺すテストの多くは Integration の同期計画の総当たり・期待の行にあり、残りの範囲（`provider-rest-main.json`）は `**/*.cs` から同期の計画の範囲の列挙を `!` で外す形なので、列挙に載せ忘れた新しいファイルはテストだけのソリューションの範囲に黙って入り、殺せる変異が生き残りに数えられる（2026-12 に 4 ファイルがそうなっていた）。照合の行 `stryker-sync-planner-files-run-with-integration`（表はスクリプトの変数ごと読み、読めなければ例外）。直下の 2 本は名前で並べ、無ければ例外にする（改名で黙って外れない）。直下のほかの `Sync` で始まるファイル（`SyncPlan.cs`・`SyncScriptBuilderBase.cs` など）は残りの範囲に置いているので並べない。直下に新しい計画のファイルを足すときは、この並びに足す。
    - 休止中の範囲の数え方：project ごと休止した範囲（いまは無い）は、その project が正本に入らないので数えない。休止していない範囲が残る project の休止中の範囲（CodeGen の診断・クエリ・残りの 3 本）は、そのファイルを覆ったものとして数える（数えないと、休止しただけのファイルが漏れとして赤になり、数えれば休止中の範囲とほかの範囲の重なりも赤になる）。CodeGen の残りの範囲（`codegen-rest.json`）は、`**/*.cs` からほかの CodeGen の範囲のファイルを `!` で外す形で、変異させないファイルを休止として名指しする（下の「CodeGen の範囲」）。
- 時間（2026-11・手元の 24 論理コア・並列度 8）：Model は 74 分（ビルドと初回のテスト実行 4.4 分・テスト 1 件ずつのカバレッジの取得 29.7 分・変異の検査 39.8 分＝1 件 5.7 秒）、エスケープは 53 分（変異の検査 1 件 17.6 秒）。カバレッジの取得はテストの数で決まり、範囲の大きさに依らない固定の費用（範囲を 1 つ割るたびに 1 回増える）。
  - ホストのランナー（4 vCPU）では Stryker の並列度の既定がコアの半分（2）になり、Model でも上限に届く見込みなので、mutation.yml は並列度 4 を明示する。Model は初回の CI（2026-11-08）で 3 時間 34 分。
  - 週 1 回の各行の CI の見込み（2026-11-09 の手元の実測から。ジョブの上限は 330 分）：固定の費用＝ジョブの開始・ビルド・初回のテスト約 20 分＋カバレッジの取得約 100 分（初回の CI の Provider の実測 96〜103 分。手元は 17.7〜35 分で揺れた）≈ 2 時間。変異の検査の CI の壁時計＝手元の実行器の合計 × 1.25 ÷ 4（手元の並列度 8 で 27 分の範囲が CI で 68 分だった比）。同期の計画 約 3.2 時間（1 本だった間の見込み。2 本に分けた後の見込みは下の項）・差分 約 4.2 時間（static 25 件が実行器の合計 362 分）・残り 約 3.4 時間・型のトークン 3.2〜4.0 時間・型の表記 3.0〜3.6 時間。
  - CI の実測（成果物のログの段の時刻）：Model の 1 本の時代は 3:10〜3:43（起動〜初回のテスト 13〜15 分・カバレッジの取得 76〜115 分・変異の検査 94〜128 分。変異の数は 416〜422 で増えていない）。カバレッジの取得は、テストの時間の和（927 秒）ではなく 1 件あたり約 1 秒の取得の手間 × 約 15,000 件で決まる。変異の検査は Model の変異を通る生成のテスト（`CodegenCaseTests` の各部・`CodegenSuccessMatrixTests` の各部・`CultureInvariantGenerationTests`・`DslConditionFuzzTests`）が占める。Provider（2026-11-09）は差分 4:30・型の表記 4:09・型のトークン 4:04・同期の計画と残り 3:19 で、長い 3 本は static の変異のファイルで決まる。
  - 目安：ジョブの上限は 330 分で、1 ジョブ 4.5 時間未満（上限まで 1 時間の余裕）を目安にする。2 回続けて 5 時間を超えた範囲は、理由つきの休止（`PausedStrykerTargets`）を相談する。以前は「1 ジョブ 3 時間未満に割る」を目安にしていたが、実績と合わなくなった。
    - 2026-11-28 の週 1 回（run 46155108694）：差分 1:49・差分の残り 1:47・残りの重い 6 本 3:26・再構築の判定 4:14・残り 4:37・型の表記 4:53・同期の計画の文 4:55・同期の計画の選択は 330 分で取り消し・型のトークン 5:28。
    - 毎日の Model（2026-11-25〜28 の 4 回）：制約名 2:17〜4:02・残り 2:33〜3:21・表と列 1:48〜2:49。2026-12-08 は制約名が上限の 330 分で取り消され、12-09（run 48380377928）は制約名 5:29・残り 4:48・表と列 3:46 だったので、流すテストを絞った（下の「Model の範囲の流すテストを絞る」）。
    - 範囲を割っても固定の費用（起動・初回のテスト・テスト 1 件ずつのカバレッジの取得）は減らない。取得は流すテストの数で決まり、遅いランナーで 1.5〜3 時間かかる。だから長い範囲は、割るより先に流すテストを絞れるかを見る（同期の計画の範囲・Model の範囲・Provider のほかの 6 本は絞った。下の「流すテストを絞る」「Model の範囲の流すテストを絞る」「Provider の範囲の流すテストを絞る」）。
    - 行列に max-parallel は付けない（毎日・週 1 回の壁時計は最も遅い行で決まり、行を足しても延びない。土曜は Model 3 本と Provider 10 本と CodeGen のエスケープに普段の CI・夜間が重なって 17 本前後になるが、公開リポジトリの同時に走るジョブの上限 20 に届かない。絞ると全体が延びて翌日の 04:16 UTC に近づく）。
  - static の変異を持つ 1 ファイルの範囲：`provider-rebuild-detector.json`（`TableRebuildAttributeDetector.cs`・static 25）・`provider-sql-type-text.json`（`SqlTypeText.cs`・static 18）・`provider-type-token.json`（`CanonicalTypeToken.cs`・static 26）。static の変異は範囲が発見した全部のテストで検査するので、1 件の検査の時間は発見したテストの数で決まる。`mutate` はファイル単位でしか割れない（文字の範囲は使わない）ので、割っても縮まず、流すテストを絞ると縮む（3 本とも絞った。下の「Provider の範囲の流すテストを絞る」）。止める基準はほかの範囲と同じ（2 回続けて 5 時間を超えたら休止を相談する）。
  - 割れない範囲：`model-constraint-names.json` は `ConstraintNames.cs` 1 ファイルだけの範囲で、static の変異は 0。ファイル単位でしか割れないので、ほかの Model の 2 本より長い（上の実測）。止める基準はほかの範囲と同じ。2 回続けて 5 時間を超えた（12-08・12-09）ときは、休止でなく流すテストを絞った（長いのは流すテストの数で決まる固定の段のため）。
  - 同期の計画は 3 本に割り、どれも 1 ジョブ 4.5 時間未満にする。割り方はファイル単位で、変異の検査の時間（実行器 4 つの延べの秒数）がおよそ等しくなるように決める。変異 1 件の検査は選択の仕組みと規則が 30〜40 秒、Assessment と Scheduling が 10〜20 秒と 2〜3 倍違うので、数でなく時間で割る。数え方は、ログの実行器ごとの「Testing mutant(s) ["N"]」から「Test run for "N: …" is」までの時間を、変異の番号でファイルに振り分けて足す。番号は製品のソースが同じなら実行をまたいで同じで（Stryker は範囲に依らず project の全部の変異を作ってから範囲で印を付ける）、ファイルは同じソースで流した範囲の結果の JSON から引く。ログの「Mutating （ファイル）」の行の後に続く「Mutant N created」でファイルを決めない（変異は並列に作られ、行が別のファイルの行と交ざる）。
    - `provider-sync-selection`：`SyncPlanner.cs` から分けた 7 ファイルと `Sync/Selection/` の仕組みの 6 ファイル（`SelectionContext.cs`・`SelectionRule.cs`・`SelectionWithdrawals.cs`・`Withdrawal.cs`・`SelectionState.cs`・`RemainingLiveConstraints.cs`）。検査する変異 365 件（ほかに NoCoverage 12 件）。延べ約 33,800 秒（2026-12-19 のランナー。取り消しまでに検査した 282 件の 28,869 秒を、手元の変異ごとの時間の比で 365 件へ広げた値）。
    - `provider-sync-selection-rules`：除外の規則の表の 9 ファイル（`SelectionRules.cs` と、`SelectionRules.*.cs` のうち文の範囲に置いた 3 本を除く 8 本）。検査する変異 246 件（ほかに NoCoverage 4 件・static 3 件）。延べ約 34,900 秒（同。取り消しの前に全部を検査していた）。
    - `provider-sync-steps`：`Sync/` の State・Steps・Scheduling・Assessment・TableRebuilds と `StepPlanner.cs`、選択の規則のうち後から足した 3 本（上の割り方）。
    - 見込み（固定の段＝起動・初回のテスト・カバレッジの取得は 2026-12-19 で 63 分、検査は延べ ÷ 4）：12-19 のランナーの速さで、規則 約 3.5 時間・選択の残り 約 3.4 時間。選択と規則が 1 本だった 12-19 は、上限の 330 分で取り消された（611 件のうち 528 件まで判定）。CI の時間は 3 回以上のジョブで確かめる。
    - 手元の時間は上限の目安にだけ使い、割り方の釣り合いには使わない。手元の 2026-12-20（24 論理コア・並列度 8・ほかの区切りのビルドと狭いテストと CPU を分け合った）は、選択の残り 50 分（初回のテスト 2 分・カバレッジの取得 20 分・検査 27 分＝延べ 12,704 秒）・規則 33 分（同 2 分・11 分・15 分＝7,164 秒）で、CI の延べとの比が範囲で違う（12-19 に検査した同じ変異で、選択の残り 2.7 倍・規則 4.9 倍）。
    - 点数（手元の 2026-12-20）：選択の残り 82.23%（Killed 307・Survived 55・Timeout 3・NoCoverage 12）・規則 85.60%（Killed 214・Survived 32・Timeout 0・NoCoverage 4）。12-19 の CI が判定した 528 件と NoCoverage の 16 件は、変異ごとに状態が全部同じだった（Timeout の 3 件は同じ `ColumnReorders.cs` の変異）。割っても落とした変異は無い。
  - 予定の時刻は 04:16 UTC の直後（毎日 `17 5 * * *`・土曜 `47 5 * * 6`）。定時の起動はこのリポジトリで 3〜7 時間遅れる（mutation.yml・nightly.yml とも。2026-11）。04:16 UTC 付近で起動から 4.5 時間ほど以上のランナーが失われたことがある（2026-11-14・15 に 4 本が「The hosted runner lost communication with the server」で切断。経過だけの説は経過 4:33 を越えて生きたジョブと、時刻だけの説は 04:16 をまたいで成功したジョブと合わず、切れたジョブはログが残らないので原因は分けられない）。04:16 の直後に置けば、遅れが 18 時間を超えない限り 04:16 をまたがず、ジョブを短くするのと合わせてどちらの説にも効く。
  - Timeout は Stryker が殺したと数える。1,000 件以上のテストが通る行の Timeout は「落ちるのに時間がかかった」か「生き残り」かが分からないので、要約の Timeout の列は Killed と分けて読む。
  - GUI のテスト（108 件）だけが殺した変異は、Model・エスケープとも 0 件だった（2026-11）。
- 上流の不具合（Stryker.NET の MTP の実行器の 2 件。どちらも 5.2.0 で直っている＝`.config/dotnet-tools.json` の版）：
  - カバレッジの取得の時間切れの連鎖（https://github.com/stryker-mutator/stryker-net/issues/3871。5.2.0 で直った）：カバレッジの取得でテストが 1 件時間切れになると、実行器がテストのホストを強制的に止め、カバレッジの受け渡しのファイル（%TEMP% の stryker-epoch で始まるもの）が残って、後に続くテストが受け渡しを待ちきれず次々に Dubious になる。Dubious のテストは全部の変異に足されるので、変異の検査が全テストで遅くなる。上限は今も取得の最も重いテストより長くして時間切れそのものを出さない（上の 300 秒）。要約はカバレッジの取得の時間切れと Dubious の数を出し続ける（0 が正常）。
  - 変異の有無の判定の競合（https://github.com/stryker-mutator/stryker-net/issues/3915。5.2.0 で直った）：変異の有無の判定（`IsActive`）が呼ばれるたびに共有の写像のビューから変異の番号を読み、並列のテストのスレッドがそこで競合する。計装の点が多い範囲（CodeGen 8,093・Provider 3,386）で多くのテストが通る変異は、変異の下のテストが極端に遅くなって上限に当たり、殺すテストの無い変異まで Timeout（殺したと数える）になる。
  - 5.0.0 の結果と比べるときの読み方（model-entity の手元の実測・2026-12-14）：
    - 点数は下がって見えるが、殺す力は変わらない。判定の競合の下で Timeout だった殺すテストの無い変異が Survived として見えるため（model-entity は Timeout 3 → Survived 3 で 100% → 92.11%。3 件は既定値の文字列 `"NewColumn"`・`"int"`・`"NewTable"` を空にする変異で、読みは上の「残る変異の読み方（Model の 3 範囲）」）。
    - 変異の数と CompileError の数が変わる。5.2.0 はコンパイルの失敗の扱いを変えたので、model-entity の CompileError は 22 → 6 になる（6 件はコンパイルされて Killed、10 件は作られない）。CompileError は点数の分母に入らないので、この変化は点数を下げない。
  - static の変異（静的な初期化子の中の変異）は Stryker が全テストで検査する（`will be tested against ("all")`）。5.2.0 の手元の型の表記（発見 5,366 件・並列度 8・2026-12-14）では、static の 18 件を含む変異の検査の段の全体が 33 秒だった（18 件とも Survived。上の「static の変異の Survived の読み方」）。static の変異を持つファイルは行を分けて費用を抑える（型の 2 本）。`ignore-methods` は呼び出しと `new` の式にしか当たらず、静的な初期化子を設定で外す手段は無い。要約は static の変異の数とそのうちの Timeout を範囲ごとに出す。
- 同期の計画の 3 つの範囲（provider-sync-selection・provider-sync-selection-rules・provider-sync-steps）は Integration を足したソリューションで流す。同期の計画の変異を殺すテストの多くは Integration の Docker の要らないテスト（同期計画の総当たり・期待の行・能力の組の網）にあり、QuickER.Tests だけでは 40.33%（NoCoverage 184）だったのが 80.11%（NoCoverage 35）になる（2026-11-09）。
  - コンテナを起動しない：起動スクリプトの表が `QUICKER_SKIP_DOCKER=1` を立て、厳格モードの宣言 `QUICKER_REQUIRE_DOCKER` を外す。Testcontainers を使うフィクスチャは、どれもコンテナを起動する前に `DockerRequirement.SkipReason` を呼び、変数が立っていれば起動を試みずに使えない扱いになる（`DOCKER_HOST` を届かない値にしても Testcontainers は次の候補の名前付きパイプへ落ちて本物の Docker を見つけるので、使えない）。CI の windows-latest では変数が無くてもコンテナは自動でスキップになるが、Docker が動く手元（厳格モード）で実 DB の総当たりが流れると範囲が 4 時間を超える。変数で手元と CI の流すテストをそろえる。普段の `dotnet test`・CI・夜間では立てない。厳格モードと両方立っていたら `SkipReason` が断る（手で両方を立てたときの守り）。
  - 種を減らす：同じ表が `QUICKER_SYNC_FUZZ_SEEDS=100`（SQLite の総当たり。既定 2,000）と `QUICKER_SYNC_CAPNET_SEEDS=500`（能力の組の網。既定 5,000）を立てる。既定の数のままだと、SQLite の総当たり（1 回約 100 秒）がほぼ全部の変異を通り、失敗を最後にまとめて報告するので打ち切りが効かず、変異 1 回の検査が中央 100 秒になる（CI で約 10 時間の見込み）。減らすと中央 3.1 秒。既定の数で流した 242 件と同じ変異で比べた損失は、Killed 207 件のうち 2 件（1%）だった。
    - 減らした数で外れる表明は、網・SQLite の総当たりとも同じ 3 つ。
      - 既知の失敗の「載っているのに起きない」（乱数の項目）：`KnownFailureSet.Classify` が既定の数（`SeedPlan.IsDefaultCount`）でだけ数える。
      - 網羅しない組の照合：`CoverageReport.AssertGaps` が既定の数でだけ行う。
      - 必須の形の表明：種の数が普段の既定の数以上のときだけ行う（`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「能力の組の網」「照合のまとめ方」）。この門が無かったため、修正 AC2 が網の必須の形を足した後、500 種の網で SQLite の形が欠け（出るのは種 501〜600）、週 1 回の最初のテストの実行が落ちた。
      - 既定の数で必須の形の表明が効いていること（門を常に偽にする退行を止めること）は、壊し方の抜き取りでだけ確かめた。下の CI の手順は、減らした数で落ちないことしか守らない。
    - 種の指紋は、重なる種だけを照合する（同期計画の指紋は `QUICKER_SYNC_FUZZ_SEEDS` で決まる）。
    - 流れ続けるもの：一覧に無い失敗の照合・決定的な行（合格側・形の行・来歴の行・網羅の行）・期待の行・網羅の宣言の誤り。
  - 流すテストを絞る：表の `TestNamespaces`（`QuickER.Tests.Provider*`＝QuickER.Provider を SUT とする単体テストのフォルダと、Integration の `QuickER.Tests.Integration.Dialects.SyncPlanFuzz`）から、起動スクリプトが名前空間ごとに `commandLineOptions__filter-namespace__<添字>`（添字は 0 から）を立てる。
    - 仕組み：テストのプラットフォーム（MTP 2.3 以降・いまは 2.5.1）が、設定の `commandLineOptions:` の節をコマンドラインの引数として読み、環境変数の `__` を `:` と読む。テストのプロジェクトの exe はどれも Stryker の子のプロセスとして環境を受け継ぐので、xunit の `--filter-namespace` を渡したのと同じになる。
    - Stryker の test-case-filter は使わない（どの設定にも書かない）。Stryker の MTP の実行器は test-case-filter を読み、テストの exe の `--help` が `--filter` を挙げれば（QuickER.Tests の exe は挙げる）`--filter <式>` をそのまま渡す。渡るのは VSTest の書式で、名前空間の完全一致を表すプロパティが無い（`FullyQualifiedName~QuickER.Tests.Provider.` は `QuickER.Tests.Provider.Sqlite` の下も含み、除くには名前空間ごとに否定の項を並べることになって、名前空間を足したときに黙って入る）。さらに xunit は名前空間の絞り込み（simple filter）と VSTest の絞り込みを同時に使えない（`--help` の説明「You cannot combine query filters, simple filters, or VSTest filters.」）ので、クラスを除く `--filter-not-class` と組めない。
    - 発見の段で外すので、外したテストは初回のテストの実行にもテスト 1 件ずつのカバレッジの取得にも入らない。実行時のスキップでは縮まない：2026-11-28 の provider-sync-steps のログでは、発見 24,771 件をそのまま 1 件ずつ取得していて（`QUICKER_SKIP_DOCKER` でスキップになる Docker のテストも入る・1 件約 0.42 秒）、その段だけで 2 時間 36 分〜2 時間 53 分かかり、provider-sync-selection が上限の 330 分で取り消された。
    - 絞り込みは発見の件数で Integration 8,411 → 77 件、QuickER.Tests 16,374 → 5,881 件（手元の `--list-tests`・2026-11-29）。
    - 落とさない根拠：2026-11-28 の provider-sync-steps の結果（Killed 741 件）で、殺したテストは SyncPlanFuzz が 739 件（そこだけが殺した 423 件）、QuickER.Tests.Provider が 293 件（同 2 件）。ほかの名前空間（Db.UI.ImportSync・Provider の 5 方言のフォルダ・Integration.Dialects の残り）だけが殺した変異は 0 件で、2 つの名前空間で 0 件を落とす（SyncPlanFuzz だけでは 2 件落ちる）。クラスの単位に絞らないのは、テストを足したときに黙って外れるため。
    - 絞った後の CI（2026-11-29・run 46229124684 と 46229126861）：発見 5,958 件。provider-sync-steps は 4:53 → 1:42（初回のテスト 32 分 → 2 分・カバレッジの取得 2 時間 36 分 → 21 分・変異の検査 1 時間 40 分 → 1 時間 16 分）で、検査した 969 件の状態が 11-28 と 1 件残らず同じ（76.47%）。provider-sync-selection は取り消し → 1:34 で初めて最後まで流れ（82.23%）、11-28 のログで判定まで進んでいた 459 件の状態は全部同じ（Killed から外れた変異は 0 件）。
    - 呼び出し元に表より大きい添字の絞り込みの変数が残っていたら、Stryker を呼ぶ間だけ外す（残すと余分な名前空間が足されたまま届く）。外した変数は `run-environment.json` の外した変数に入り、終わったら戻す。
    - xunit は名前空間の絞り込み（simple filter）と VSTest の `--filter` を混ぜると断る。だからこの範囲では `--filter` を足さない（`-TestsOnly` も足さない）。
    - 名前空間の実在は照合の行 `mutation-script-test-namespaces-exist` が見る（改名・移動で Stryker がテストを黙って発見しなくなるのを止める）。ワークフローは `commandLineOptions__` の変数を書かない（普段の CI・夜間の流すテストが黙って減る）。
    - 副作用：同期の計画の範囲の初回のテストに GUI のテストが入らなくなる（下の GUI のテストの項の止まり方はほかの範囲だけになる）。
  - PR で捕まえる：起動スクリプトの `-TestsOnly` は、Stryker を呼ばずに、同じ手順で表の変数を立てて（外して）、表の `TestProject` を `dotnet test --no-build` で流す（流すテストは表の `TestNamespaces` の絞り込みで決まる）。変数の立て外しと finally での戻し・`run-environment.json` は Stryker の経路と共有し、ソリューションの写しは作らない。同期の計画の 3 つの範囲の表（1 つの設定を 3 つのキーが指す）は Integration の SyncPlanFuzz の 77 件（発見の件数・`FullyQualifiedName~QuickER.Tests.Integration.Dialects.SyncPlanFuzz` で絞っていたときと同じ集合）。環境が同じなので、ci.yml は provider-sync-selection で 1 回だけ流す。表に `TestProject` の無い範囲は、変数を変える前に断る（CI の範囲の取り違えを「何もしないで緑」にしない）。
    - ci.yml の build-and-test は、QuickER.Tests の全件のテストの後に、この呼び出しの手順（「変異テストの環境で同期の計画のテストを流す」）を持つ（Integration は全体のビルドに入っているので `--no-build` で流せる）。失敗で CI が赤になる。Stryker の最初のテストの実行と同じ環境でだけ落ちるテストを、週 1 回まで持ち越さないため（必須の形の門が無かったとき、この手順は網の SQLite の欠けで赤になった）。
- Model の範囲の流すテストを絞る：Model の 3 本（model-constraint-names・model-entity・model-rest）は起動スクリプトの表の同じ設定 `$modelSettings` を指し、テストだけのソリューションのまま、同期の計画の範囲と同じ仕組み（上の「流すテストを絞る」）で流すテストを名前空間に絞り、さらにテストのクラスを 1 つ除く。
  - 名前空間は 11 個の完全一致：`QuickER.Tests.Model`・`QuickER.Tests.GeneratedRemoteServiceFixture`・`QuickER.Tests.Samples`・`QuickER.Tests.GeneratedBackendParityEfCoreOnlyFixture`・`QuickER.Tests.Db.UI.ImportSync`・`QuickER.Tests.Gui.UndoRedo`・`QuickER.Tests.Mcp.Tools`・`QuickER.Tests.Gui.ViewModels`・`QuickER.Tests.Gui.Services.FormatRoundTrip`・`QuickER.Tests.Provider`・`QuickER.Tests.CodeGen.CSharp.CodegenConfig`。末尾の `*` を付けない（`QuickER.Tests.Provider*` にすると方言のフォルダの 242 件が増え、それらだけが殺す変異は無い）。
  - 除くクラスは `QuickER.Tests.Provider.DialectTypeTableTests`（型マッパーの表・3,798 件）。起動スクリプトが表の `ExcludedTestClasses` から `commandLineOptions__filter-not-class__<添字>`（添字は 0 から）を立てる。xunit は同じ種類の絞り込みを OR、違う種類を AND で読み、not の絞り込みを除くので、名前空間の和からそのクラスだけが外れる（同じ名前空間の `DialectDdlTableTests` は残る）。
  - 理由：model-constraint-names が 2 回続けて 5 時間を超えた（上の「時間」）。範囲は `ConstraintNames.cs` 1 ファイルで割れず、12-09 の段はビルド 3 分・初回のテスト 11 分・カバレッジの取得 2 時間 25 分・変異の検査 2 時間 45 分で、取得は流すテストの数で決まる（1 件約 0.49 秒＝12-09 の 17,746 件の実績）。
  - 発見の件数は 17,746 → 名前空間だけで 10,064 → クラスを除いて 6,266（手元の `--list-tests`・2026-12-10）。見込み（12-09 のランナーの速さ）は制約名 5:29 → 約 3:40・残り 4:48 → 約 3:05・表と列 3:46 → 約 2:10。変異の検査は重いテストが残す名前空間にあるので 1 割前後しか縮まない。CI の時間は main へ入った後の毎日の分で確かめる。
  - 落とさない根拠：12-09 の 3 本の結果で、Killed の変異ごとに殺したテスト（`killedBy`）の名前空間の集まりを、Survived の変異ごとに覆うテスト（`coveredBy`）の名前空間の集まりを作ると、11 個の外にしか無い変異は 0 件（Survived は NoCoverage へ変わらない）。`QuickER.Tests.Model` だけでは 3 本で 79 件を落とす（Model の振る舞いの多くを、ツール・形式の往復・DDL の表・生成のケース・ドリフトのテストが通しで殺している）。除いたクラスだけが殺した変異も 0 件。Timeout の 26 件はどれも覆うテストが残る。Killed と Timeout は絞らなくても回ごとに行き来する（12-07 → 12-09 でソースが同じまま制約名の 6 件・残りの 3 件が Killed → Timeout）ので、突き合わせでは別に数える。
  - 手元の突き合わせ（2026-12-10・24 論理コア・並列度 8・変異ごとに 12-09 の CI の結果と比べた）：
    - 時間は制約名 1:41（ビルド 1 分・初回のテスト 3.5 分・カバレッジの取得 22 分・変異の検査 73 分）・残り 1:21・表と列 0:46。
    - 表と列は全部同じ。制約名は Killed ↔ Timeout の入れ替わり 11 件（Killed → Timeout 6・Timeout → Killed 5。後者の 4 件は 12-07 → 12-09 で Killed → Timeout になったもの）と、Survived → Timeout 1 件（上の等価の `FirstOrDefault` → `First`）だけ。Killed・Timeout から Survived・NoCoverage へ移った変異は 0 件。
    - 残りは Timeout → Killed 3 件と、Timeout → Survived 5 件（`LogicalConstraints.cs` の 2 件・`QueryDefinition.cs` の既定の名前の 3 件）。読みは上の「残る変異の読み方（Model の 3 範囲）」（`LogicalConstraints.cs` の 2 件は、変異させた近道を `ForDatabase` から消したので、もう作られない）。絞ると Survived として見えるようになり、残りの点数は 94.69 → 93.13 に下がる（殺す力は変わらない。絞った後の最初の毎日の要約で「前回から」が下がって見える）。
  - 選び直し方：Stryker の結果の JSON（成果物の `reports/mutation-report.json`）の `testFiles` のソースの `namespace` 宣言でテストを名前空間に振り分け、範囲ごとに上の集まりを作る。`QuickER.Tests.Model` から始めて、まだ覆っていない変異の数 ÷ その名前空間のテストの件数が最も大きい名前空間を足していき、3 本の和の変異を 1 件も落とさない名前空間の集まりにする。除くクラスは、そのクラスだけが殺した変異が 0 件で、件数の多いものだけにする（`DialectIdentifierTableTests`〔313 件〕も 0 件だが、削れる時間が約 2.5 分なので除かない）。数えるスクリプトはリポジトリに置かない（結果の JSON の形に合わせてその都度書く）。選び直したら、手元で絞った設定の Stryker を流し、変異ごとの状態を前の CI の結果と突き合わせる。
  - 選び直す合図：夜間の要約で Model の Survived か NoCoverage が増えたとき（絞った外のテストだけが殺す変異ができた疑い）・Model を通しで殺すテストを新しい名前空間に足したとき・除いたクラスを改名・分割したとき。
  - 上の「クラスの単位に絞らない」は含める向き（足したテストが黙って外れる）の話。除く向きは、足したテストが自動で入り、除いたクラスにだけ殺せる変異ができても Survived として要約に見える。
  - 呼び出し元に表より大きい添字の `commandLineOptions__filter-namespace__*`・`commandLineOptions__filter-not-class__*` が残っていたら、Stryker を呼ぶ間だけ外す（同期の計画の範囲と同じ。同期の計画の範囲でも、残った `filter-not-class` の変数は外す）。
  - `-TestsOnly` は Model の範囲に足さない（表に `TestProject` を書かない。呼ぶと断る）。絞った集合は普段の CI の QuickER.Tests の全件の部分集合で、同じ環境で流れるので、Stryker の初回のテストでだけ落ちる形が無い。
  - 除くクラスの実在は照合の行 `mutation-script-excluded-test-classes-exist`（tests/ に `[Fact]`・`[Theory]` を持つクラスとして宣言がある・表の並びの数で最低 23 個）、名前空間の実在は `mutation-script-test-namespaces-exist`（同期の計画・Model・Provider・CodeGen のエスケープと休止中の診断とクエリの表の並びの和・範囲をまたいだ重なりも数えて最低 62 個）が見る。表の並びは複数行で書いてよい（照合の行は閉じ括弧までを読む）。
- Provider の範囲の流すテストを絞る：Provider の 7 本（provider-diff-service・provider-diff-rest・provider-rebuild-detector・provider-rest-main・provider-rest-sql・provider-sql-type-text・provider-type-token）は、起動スクリプトの表で範囲ごとの設定を指し（型の表記と型のトークンは同じ設定）、テストだけのソリューションのまま、Model と同じ仕組みで流すテストを名前空間に絞り、方言の表のクラスを除く（同期の計画の 2 本は上の「流すテストを絞る」）。
  - 範囲ごとの名前空間（前置き `QuickER.Tests.` を外して書く・完全一致）と除くクラス（前置き `QuickER.Tests.Provider.` を外して書く）と、発見の件数（手元の `--list-tests`・2026-12-14。絞る前は 17,948 件）：
    - diff-service：`Provider`・`Db.UI.ImportSync`／`DialectTypeTableTests`・`DialectIdentifierTableTests`／1,637 件
    - diff-rest：`Provider`・`CodeReverse.CSharp`・`Db.UI.ImportSync`・`Provider.SqlServer`・`Gui.Services.FormatRoundTrip`／`DialectTypeTableTests`・`DialectDdlTableTests`・`DialectIdentifierTableTests`／2,037 件
    - rebuild-detector：`Provider`・`Provider.Sqlite`／`DialectTypeTableTests`・`DialectIdentifierTableTests`／1,581 件
    - rest-main：`Provider`・`GeneratedBinaryFixture`・`Provider.MySql`・`Provider.Oracle`・`Docs`・`Db.UI.ImportSync`・`Cli`・`Gui.UndoRedo`・`CodeGen.CSharp`／`DialectIdentifierTableTests`／6,711 件
    - rest-sql：`Provider`・`GeneratedRemoteServiceFixture`・`Samples`・`Cli`・`CodeGen.CSharp.CodegenConfig`・`CodeGen.CSharp`・`Provider.Sqlite`／`DialectTypeTableTests`・`DialectIdentifierTableTests`／3,574 件
    - sql-type-text：`Provider`／`DialectIdentifierTableTests`／5,366 件
    - type-token：sql-type-text と同じ設定（下の「型のトークンの範囲」）
  - 範囲ごとに分ける理由：static の変異（静的な初期化子の中の変異）は Stryker が発見した全部のテストで検査する（上の「上流の不具合」）。範囲を合わせた集まりにすると、static の変異を持つ範囲（再構築の判定・型の表記・rest-sql の `SchemaTableEntry.cs`）が要らないテストまで流す（差分の 2 本と再構築の判定を合わせると約 3,150 件）。
  - 理由：Provider の範囲も、流すテストの数で決まる固定の段（初回のテスト 9〜12 分・カバレッジの取得 1 件 0.29〜0.54 秒）が長かった。2026-12-12 の週 1 回（run 49025893022）は差分の残り 2:46・差分 1:44・残り 4:25・SQL の残り 4:09・型の表記 5:27 で、再構築の判定は static の変異 1 件の検査の上限が約 27 分になり 2:31 で取り消された。
  - 落とさない根拠：12-12 の 5 本（再構築の判定は取り消し）と 2026-12-05 の 6 本（run 47532021084）の結果で、範囲ごとに Killed の変異の `killedBy` の名前空間の集まりと、Survived・Timeout の変異の `coveredBy` の名前空間の集まりを作ると、どちらの週も上の名前空間の外にしか無い変異は 0 件（Killed・Survived・Timeout のどれも落とさない）。比べる 2 回の Stryker の版が違うときは、Timeout から Survived へ移った変異を、絞りで外れたテストの分と読む前に手で当てて確かめる（5.0.0 の Timeout は判定の競合と重い生成のテストの時間切れで出ていた。上の「5.0.0 の結果と比べるときの読み方」）。1 週だけで選ぶと、もう 1 週の変異を落とす集まりになる（12-12 だけで選んだ rest-sql は 12-05 の 5 件を落とした）。
  - static の変異の数え方：static の変異の `killedBy` には、対象のコードに届かないテスト（時間のかかる AI の接続のテストなど）が毒と重なって偶然入る。届く範囲（そのファイルの static でない変異の `coveredBy` の和）の外のテストだけが殺した static の変異は 3 件（再構築の判定の `TableRebuildAttributeDetector.cs` の 61 行・80 行を `CopilotRuntimeClientConnectionTests` が、rest-sql の 12-12 の `SchemaTableEntry.cs` の 167 行を `CodexAppServerClientConnectionTests` が）で、手元の突き合わせで変異を手で当てて確かめる。届く範囲にいるのに名前空間の外のテスト（再構築の判定と `SchemaTableEntry.cs` の `Provider.Sqlite` の 1 件ずつ）は名前空間を足して入れた。
  - static の変異の Survived の読み方：static の変異は、テストサーバーのプロセスで型を最初に初期化した後には効かない（Stryker は変異ごとにテストサーバーを作り直さない。上の「テストの静的な状態」）。絞らない CI では、全テストを流すうちに時間切れでテストサーバーが作り直され、その後に流れた static の変異が殺されていた（順番しだい）。絞るとテストが速く終わって時間切れが起きず、static の変異は効かないまま Survived と報告される。だから static の Survived は、殺す力が無いとは限らない。
    - 新しい読み込みの文脈の表（`table:FreshContextStatics`＝`FreshContextStaticTests`）：static の集合を持つ 4 つの型（`TableRebuildAttributeDetector`・`SqlTypeText`・`SchemaTableEntry`・`CanonicalTypeToken`）を、行ごとに `QuickER.Provider.dll` を読み込み直して初めて使う。読み込み直した型はその時点の変異の下で初期化し直すので、テストサーバーを使い回しても static の変異を殺す。語と種別名の一覧は表が正本で、製品の集合から写さない（集合の行が製品の集合と同じかを確かめ、語ごとの行がその語だけで答えの変わる入力を流す）。static の集合に語を足すか減らすと、表が赤になるので、表にも同じ語を書く。
    - 毒は static でない変異にも及ぶ：テストサーバーは作り直した直後に番号の若い static の変異から流すので、どのサーバーも型を static の変異の下で初期化しうる（rebuild-detector の手元の 2 回で、8 つの実行器のうち 6 つが効く static の変異の下で初期化していた）。そのサーバーでは、その語を見るテストが寿命のあいだ落ち続け、検査するテスト（`coveredBy`）にそのテストを含む static でない変異が、変異と関係なく Killed になる（偽の Killed）。どの実行器で流れるかは並列の進み方で決まるので、static の変異を持つ範囲は、static でない変異の Killed も Survived も回ごとに動く。新しい読み込みの文脈の表は static の変異そのものを殺すが、この毒は消さない（既定の読み込みの文脈で型を最初に初期化するのが static の変異の下になる、という Stryker の並べ方から来る）。
    - 当たる範囲は、static の変異を持つファイルの型を触るテストのある 4 つ：rebuild-detector（`TableRebuildAttributeDetector.cs`・static 25）・sql-type-text（`SqlTypeText.cs`・static 18）・type-token（`CanonicalTypeToken.cs`・static 26）・rest-sql（`SchemaTableEntry.cs` 2・`QueryParameterTypeResolver.cs` 1）。rebuild-detector を同じソース・版・設定で手元で 2 回流すと、10 件の状態が入れ替わり（Killed → Survived 6・Survived → Killed 4）、そのうち 9 件は static でない変異だった（2026-12-20・点数 85.51% と 84.06%。2026-12-19 の CI は 79.71%）。
    - 点数の目安（2026-12-19 の CI・5.2.0 の絞った設定。偽の Killed を含み回ごとに動くので、上下の 1 回だけで空きと読まない）：sql-type-text 53.19%（static 18 件が全部 Survived。新しい読み込みの文脈の表を足した手元の実行〔2026-12-20・並列度 8〕は 91.49% で、static の 18 件は全部 Killed＝どれも表の集合の行と語の行の 2 件が殺す・Timeout 0・Survived は static でない 4 件）・rest-sql 89.66%・rebuild-detector 79.71%・type-token 99.09%（2026-12-14 の手元）。
    - 手で当てる確かめ方：変異を 1 件ずつソースに当て、`QuickER.Tests` をビルドし、新しいプロセスで範囲の集合を流す（集合は起動スクリプトの表と同じ `commandLineOptions__filter-namespace__<添字>`・`commandLineOptions__filter-not-class__<添字>` の変数で絞る）。落ちたテストが 0 件なら本当の生き残り。対照に、範囲の語を空にする変異を 1 件当てて落ちることを確かめる。戻した後は更新日時を今にしてビルドし直す（古い時刻のまま戻すと、壊した版の DLL が残る）。
    - 週 1 回の要約で static の変異を持つ範囲の Survived を読むときは、static の変異も static でない変異も、手で当てて確かめてから空きと数える（要約の static の変異の数と、範囲の結果の JSON の `static` で見分ける）。手で当てて確かめた本当の生き残り（2026-12-20）と、その後の扱いは次のとおり。
      - 殺した変異：rebuild-detector の `TableRebuildAttributeDetector.cs` の `--` のコメントの始まりの判定（`c == '-' && i + 1 < sql.Length` の `&&` → `||`）と、ブロックのコメントの後の `continue` の削除は、`table:FreshContextStatics`（行 `detector-lone-minus-is-not-comment`・`detector-block-comment-leaves-only-separator`）が殺す。rest-sql の `QueryParameterTypeResolver.cs` の参照元の列の無いパラメータの判定（`&&` → `||`）は、`Dialect/Types`（行 `param-sqlserver-with-source-column-token-not-collected`）が殺す。DEFAULT の正規表現の大文字小文字の無視を外す変異は、元から `table:FreshContextStatics`（行 `detector-default`）が殺している。
      - 実際の入力では到達しない変異（Survived のまま残す・行を足さない）：`TableRebuildAttributeDetector.ExtractTableParts` の空の SQL の本体（1 つ目の `string.Empty`）を空でない文字列にする変異と、最外の括弧の後ろの部分を集める枝の `continue` の削除。前者は本体の文字列にどの語も当たらなければ答えが変わらない（Stryker の `"Stryker was here!"` では変わらない）。後者は括弧の後ろに `(` がある入力でだけ答えが変わる（その後ろの文字が本体にも足され、本体の語として数える）。
      - 到達しない根拠の範囲：確かめた入口は、`Detect` を呼ぶ src の 2 か所（`SqliteSchemaImporter` の AUTOINCREMENT の判定と、評価の規則 `AssessmentRules.TableRebuildsDroppingColumnAttributes`）だけで、どちらも SQLite が解析して `sqlite_master` に持つ `CREATE TABLE` の原文を渡す。SQLite の表のオプションは `WITHOUT ROWID`・`STRICT` だけで括弧を持たず、コメント・引用は括弧の後ろの部分の判定より前に取り除く。覆わない入口は、SQLite が解析していない文を渡す呼び出し（利用者・ほかの方言の文・手で組んだ文）で、そういう呼び出し側を足すと後者の変異は到達するようになり、この読みは外れる（そのときは括弧の後ろの `(` の扱いを決めて行を足す）。
  - 除くクラスは方言の表の 3 つ（`DialectTypeTableTests` 3,798 件・`DialectDdlTableTests` 1,118 件・`DialectIdentifierTableTests` 313 件）に限り、その範囲でそのクラスだけが殺すか覆う変異が 2 週とも 0 件のときだけ除く（除くと落とす数は、差分の DDL の表 56・再構築の判定の DDL の表 2・残りの型の表 10 と DDL の表 417・SQL の残りの DDL の表 229・型の表記の型の表 30 と DDL の表 8）。
  - 手元の突き合わせ（2026-12-13〜14・8 並列・ソースは CI と同じ。CI は 12-12、再構築の判定だけ 12-05）：6 本とも、片方にしか無い変異は 0 件で、絞りで殺せなくなった変異も 0 件。手元の時間は差分 0:10・差分の残り 0:09・再構築の判定 0:11・残り 0:55・SQL の残り 0:50・型の表記 0:12。
    - 差分と差分の残りは、変異ごとの状態が CI と全部同じ。
    - ほかの 4 本で CI の Killed・Timeout から Survived へ移った変異は、全部ソースに手で当てて流した。static でない変異は、絞った集合でも、CI で殺したか覆った集合の外のテストでも殺せない本当の生き残りだった（CI の Timeout は重い生成のテストの時間切れ、CI の Killed は同じテストサーバーに残った状態による偶然）。static の変異は上の読み方のとおり。
  - 見込み（12-12 のランナーの速さ・CI で 3 回見るまでは見込み）：差分 1:44 → 約 0:20・差分の残り 2:46 → 約 0:30・残り 4:25 → 約 2:20・SQL の残り 4:09 → 約 1:45・型の表記 5:27 → 約 1:50・再構築の判定は static の変異が 16,923 件でなく 1,581 件で流れるので大きく縮む。週 1 回の Provider の 6 本の和は約 23 時間から 7〜8 時間の見込み。
  - 選び直し方：Model と同じ（上の「Model の範囲の流すテストを絞る」）。ただし範囲ごとに、直近 2 回の週 1 回の結果の両方で落とさない集まりにし、static の変異は届く範囲の外のテストだけの殺しを数えない。除くクラスは方言の表の 3 つの中から、上の 0 件の条件で選ぶ。
  - 選び直す合図：週 1 回の要約で Provider の static でない変異の Survived か NoCoverage が増え、その変異を手で当てて新しいプロセスで範囲の集合を流しても生き残るとき（要約の増減だけでは選び直さない。static の変異を持つ 4 つの範囲は、上の毒で点数が回ごとに動く）・範囲のファイルを改名・移動したとき（`stryker/provider-*.json` の `mutate`）・テストの名前空間を改名したとき・範囲の変異を殺すテストを別の名前空間へ移したとき・除いたクラスを改名・分割したとき。
  - `-TestsOnly` は Provider の 7 本に足さない（Model と同じ理由。呼ぶと断る）。
- 型のトークンの範囲：`provider-type-token.json`（`CanonicalTypeToken.cs`）は、起動スクリプトの表で型の表記（`provider-sql-type-text`）と同じ設定を指す（写しを作らない）。どちらも型の表記と型のトークンを読む `QuickER.Tests.Provider` のテストが殺す範囲だから。
  - 根拠（Stryker 5.2.0・手元の 8 並列・2026-12-14）：絞ると 11 分で、点数は 99.09%（絞らない CI の 2026-11-28 と同じ・static の 26 件も全部 Killed）。NoCoverage の 1 件（`TryParseScaleArg` の失敗の枝の `return false`）は手で当てても、集合の外のテスト（12,504 件）と除いた識別子の表（313 件）のどれも殺さず、絞りで落とした変異は 0 件。
  - 絞らない形は、static の変異を全テストで検査する間に GUI のテストで止まり（8 つのテストサーバーのうち 7 つが Markdown 表示の表の行で書き込みを止めた）、2.5 時間で変異 109 件のうち 21 件しか始まらなかった。
  - CI の時間はまだ測っていない（見込みはほかの Provider の範囲の手元と CI の比から 1.5〜2 時間）。2 回続けて 5 時間を超えたら、下の「休止の基準」で休止を相談する。
- CodeGen の範囲：エスケープ（`codegen-escapes`）は週 1 回の一覧で流し、診断（`codegen-diagnostics`）・クエリ（`codegen-queries`）・残り（`codegen-rest`＝ほかの 3 本の範囲に入れていない CodeGen のファイル）の 3 本は週 1 回の一覧から外して設定を残す（照合の行 `mutation-targets-match-stryker-configs` の理由つきの休止の一覧 `PausedStrykerTargets`。設定の実在・一覧に無いこと・理由が具体的なことをその行が照合し、`stryker-mutate-globs-match-files`・`stryker-configs-report-only` は休止中の設定にも掛け続ける）。
  - 休止の理由：変異 1 件の検査の時間は、その変異の下で流すテストの数で決まる（エスケープの 46 件で、1 件の時間＝22 秒＋0.247 秒 × 流すテストの数・相関 0.89。手元の並列度 8・2026-12-14）。CodeGen の生成を回すテストが変異 1 件ごとに多く流れ、1 範囲が CI の上限 330 分に収まらない。
    - 診断：変異 270 件の流すテストは平均 1,190 件（延べ 321,457 件）で、CI の見込みは約 11.8 時間（手元の途中までの実行は 77 件で止めた。1 件の中央 384 秒・最大 1,403 秒・取得の時間切れと Dubious は 0）。
    - クエリ：除くクラスの 3 つを除いた集合で、static でない 430 件の流すテストは平均 84 件だが、残す `DslConditionFuzzTests`（下の項）がほぼ全部の変異で流れて 1 件 60〜228 秒が足され、CI の見込みは約 5〜11 時間（TypeChecker の static の 53 件も検査されると、さらに約 8 時間）。
    - 残り：CodeGen の計装の点の大半（2026-12-14 の生成で CodeGen の全体の変異は 8,873 件）で、生成を回すテストが変異 1 件ごとに千件単位で流れる。
  - 再開の合図：範囲の変異 1 件あたりの流すテストの数を減らしたとき（例：生成を回すテストを、Stryker の下でだけ軽い代わりの網に差し替える）。見積もりは、Stryker のログ（`-L`）の「Mutant N will be tested against (K) tests」の K の延べ（static の変異は「("all")」＝発見した全部のテスト）× 手元の並列度 8 で約 0.37 秒、CI はその 2.5 倍で出し、カバレッジの取得の固定の段を足して 4.5 時間未満なら、手元で測ってから一覧へ戻す。
  - エスケープの CI の見込みは約 2.4 時間：手元の実測（2026-12-14・並列度 8）は全体 60 分（起動と初回のテスト 6.5 分・カバレッジの取得 37.6 分・変異の検査 16 分＝実行器の合計 5,900 秒）。CI（4 コア）は、起動と初回のテストを約 20 分（ほかの範囲の実績）、取得を手元の 2.5 倍の約 94 分（Provider の初回の CI の取得の実測 96〜103 分と同じくらい）、変異の検査を実行器の合計 × 1.25 ÷ 4 の約 31 分と見込む。最初の CI の実測（2026-12-19）は 4:24 で、見込みの倍近い。CI の実測で 2 回続けて 5 時間を超えたら、上の「休止の基準」で休止を相談する。
  - 流すテストの絞り込み（escapes）：起動スクリプトの表に `codegen-escapes` の行（照合の行 `mutation-script-test-namespaces-exist`・`mutation-script-excluded-test-classes-exist` が照らす）を持ち、流すテストを 7 つの名前空間（`QuickER.Tests.CodeGen.CSharp*`・`QuickER.Tests.Generated*`・サンプル・公開 API・CLI・MCP・形式の往復）に絞る。
    - 名前空間の選び方：範囲のファイルの行のうち、集合の外のテストが覆う行を coverlet で出し（集合の外を 1 回と、外の名前空間ごとに 1 回ずつ）、その行を全部覆う名前空間を足す（2026-12-14：`GeneratedLiteralText.cs` の外が覆う 23 行は形式の往復が全部を覆い、ほかの 12 の名前空間は 19 行）。
    - 除く 4 クラス（`CultureInvariantGenerationTests`・`DslConditionFuzzTests`・`NameIdentityGenerationFuzzTests`・`QueryParameterNameSafetyTests`）：計装の下で 1 件の取得が上限を超えて Dubious になり、Dubious のテストは全部の変異の検査に足されるので、殺すテストがすぐ落ちない変異がどれも上限（約 10 分）まで延びる（2026-12-14 の手元の実行で、46 件のうち 2 件が 2 分台の Killed、2 件が約 10.5 分の Timeout、6 件が 16 分たっても終わらず、見込みが上限の 1.5 時間を超えた）。
    - 残余：除いた 4 クラスは、CodeGen の範囲の変異を Stryker の下では殺さない。4 クラスと集合の外のテストだけが覆う行にある Survived・NoCoverage は、流した後に変異を手で当てて 4 クラスと集合の外の名前空間で確かめ、その結果をこの項に書く。
    - 除いた後の手元の実行（2026-12-14・並列度 8）：取得の時間切れ 0・Dubious 0 で、46 件の検査は 16 分（1 件の中央 25 秒。約 1,600 件のテストが覆う 10 件は 500 秒前後で Killed）。Killed 39・Survived 6・Timeout 1（112 行の `i--` の無限の繰り返し）。Survived の 6 件（`MustEscape` の 44・45・49 行と `AppendRegularLiteralBody` の 109 行）は、手で当てても 4 クラスと集合の外の 12 の名前空間のどれも殺さず、除いたことで殺せなくなった変異は 0 件。6 件は `QueryLiteralEscapeScanTests` の 2 つの水準（正しいサロゲートの対をリテラルの綴りに生のまま書くこと・文字列の先頭と末尾の対になっていない上位サロゲート）が殺す（手で当てて、6 件とも赤になることを確かめた）。
    - 診断の範囲は、表に `codegen-diagnostics` の行を持つ（名前空間はエスケープの 7 つに CodeGen.UI を足した 8 つ・除くクラスはエスケープと同じ 4 つ）。除く 4 クラスが覆う範囲の行は、どれも 4 クラスを除いた集合も覆う（coverlet・2026-12-14。範囲の 6 ファイルで、4 クラスだけが覆う行は 0）。
    - クエリの範囲は、表に `codegen-queries` の行を持つ（名前空間はエスケープの 7 つに MCP のツールを足した 8 つ）。除くクラスは `DslConditionFuzzTests` を残した 3 つ。`DslConditionFuzzTests` は docs の意味をオラクルで照らしてクエリの範囲の変異を殺す網で、除くと意味を変える変異が生き残りに数えられる（このクラスだけが覆う行は範囲の 841 行のうち 24 行〔coverlet・2026-12-14〕で、行の数より殺す力の差が大きい）。設定の上限（`additional-timeout`）はほかの CodeGen の範囲と同じ 120 秒で、再開するときは、計装の下のこのクラスの取得の時間（228 秒・2026-11-09）より長くして、取得の時間切れ（Dubious）そのものを出さないかを先に測る。
- 休止の基準：上の時間の止める基準（2 回続けて 5 時間を超える）のほか、点数が何週も同じで、範囲のファイルが変わっていない範囲は、時間が長ければ休止の候補にする。そういう範囲は流しても新しく分かることが無く、週 1 回の長い枠を使うだけになる。再開の合図は、その範囲のファイルの変更。休止は `PausedStrykerTargets` に理由つきで載せ、設定は残す（CodeGen の休止中の範囲と同じ照合が掛かる）。
- 夜間の実行は `.github/workflows/mutation.yml`（nightly.yml と別のファイル。nightly.yml のガードは「ジョブ＝3 つ〔単体の 1 つと、Integration を裏返しの絞り込みで分けた 2 つ〕・60 分以内」で、数時間の Stryker と合わないため）。
  - トリガーは schedule の 2 つ（毎日 `17 5 * * *`＝Model の 3 本・土曜 `47 5 * * 6`＝Provider の 10 本と CodeGen のエスケープ。時刻の理由は上の「時間」）と workflow_dispatch（`scope`：nightly / weekly / all と、1 つの範囲を名指しする任意の `target`）だけ。`target` は設定のファイル名から `.json` を除いた名前で、休止中の範囲も流せる（休止中の範囲の再開の合図の手段）。指定すると `scope` は使わない。plan のジョブが値を環境変数で受けて `^[a-z0-9-]+$` の形を確かめ（run の中に式で埋めない）、設定のファイルが無ければ起動スクリプトが断る。`permissions: contents: read`。同時実行の組は `mutation-` に定時か名指しの範囲か範囲の組を続けたもので、取り消さない（週 1 回の長い実行が毎晩の実行を待たせない）。
  - 小さなジョブ `plan` が範囲の一覧（stryker の設定のファイル名）から行列を決め、`mutation` ジョブ（windows-latest・`timeout-minutes: 330`）が `dotnet tool restore` → `./scripts/run-mutation.ps1 -Target <範囲> -OutputDirectory <ランナーの一時領域> -Concurrency 4` を流し（ワークフローは `dotnet stryker` を直に呼ばない）、結果（HTML・JSON・ログ）を `if: always()` の成果物に 14 日残す。点数で赤にする引数（`--break-at` など）をコマンドに足さない。
  - GUI のテストは、範囲の表の名前空間に入るものだけが Stryker の初回のテスト実行に入る（いまは Model の範囲の `Gui.UndoRedo`・`Gui.ViewModels`・`Gui.Services.FormatRoundTrip` と、Provider の範囲の `Gui.UndoRedo`・`Gui.Services.FormatRoundTrip`と、CodeGen のエスケープの範囲と休止中の診断とクエリの範囲の `Gui.Services.FormatRoundTrip`）。GUI のテストを外す仕掛けは持たない。GUI のテストが 1 件でも落ちると Stryker 全体が止まる（`break-on-initial-test-failure`）ので、夜間の実行で GUI のテストの一時的な失敗が出たら、範囲の名前空間の選び方の中で外すかを見直す（休止中の範囲を再開するときも同じ）。手元では 2026-11-09 に、画面の状態で `CanvasViewportBehaviorSpaceKeyTests` の 1 件が単独でも 1 時間半落ち続け、Stryker が 2 回止まった（ホストのランナーでは起きていない）。
- 要約：Stryker の後、`mutation` ジョブは前回の要約をキャッシュ（`actions/cache/restore`・鍵は範囲ごとの前置き）から戻し、QuickER.Tests の入口 `MutationSummaryTests.WriteSummary_FromEnvironment` を環境変数（`QUICKER_MUTATION_REPORT_DIR`＝Stryker の `-O`・`QUICKER_MUTATION_TARGET`＝範囲・`QUICKER_MUTATION_SUMMARY_DIR`）つきの `dotnet test` で呼び、要約を `actions/cache/save` で次の実行へ渡す。要約は Step Summary と `summary.md`・`summary.json`（成果物にも入る）。
  - 中身（本体は `TestSupport/MutationSummary.cs` の `MutationSummaries`）：影響の地図の単位ごとの変異の数・Killed・Survived・NoCoverage・Timeout・Dubious（Dubious のテストが通る流した変異）・スコアと前回からの増減、合計の CompileError・Ignored、Safe Mode で外れたメソッドとその中の CompileError の数、Dubious のテストの数（多ければ取り直しを検討する）、どの単位にも入らないファイル。
    - カバレッジの取得の時間切れ（ログの「Test run timed out while capturing per-test coverage」のテストを、結果の JSON の testFiles の名前に引く）と、続いて受け渡しを待ちきれなかったテストの数（#3871 の連鎖）。どちらも 0 が正常。
    - static の変異の数とそのうちの Timeout（範囲の中の流した変異のうち結果の JSON の static が真のもの）。
    - テストの型の初期化の失敗（テストサーバーのログの型ごとの回数。0 が正常。上の「テストの静的な状態」）。
    - 実行の環境（結果のフォルダの `run-environment.json`：ソリューション・立てた変数・外した変数。無ければ「記録なし」）。テストのサーバーを起動できずに止まった Stryker を呼び直した回数（`testServerStartRetries`）が 1 以上なら、その下に 1 行を添える（フィールドの無い記録は 0 と読む）。`QUICKER_SKIP_DOCKER=1` には「Docker の要るテストは流さない」、種の数の変数には「網羅しない組の照合などが外れる」、`commandLineOptions__filter-namespace__` の変数には「流すテストをその名前空間に絞った」、`commandLineOptions__filter-not-class__` の変数には「流すテストからそのクラスを除いた」を添える。飛ばしたテストの件数は Stryker の結果にもログにも無いので数えない（どのフィクスチャも飛ぶことは照合の行 `stryker-docker-fixtures-honor-skip` が固定する）。
    - 足したフィールドは既定値を持ち、前の版の `summary.json` も「前回」として読み戻せる。
    - 1 つの単位を複数の範囲に割った（Model は 3 本・Provider は 10 本）ので、単位の行の数とスコアはその範囲のファイルの分だけで、単位の全体は同じ実行の範囲の要約の和。前回からの増減は範囲ごと（キャッシュの鍵が範囲の名前）で、範囲を割った最初の回は「前回なし」になる。
  - 単位は地図と同じ宣言から作った `ImpactMap.UnitOf`（写しを作らない）。範囲は設定の `mutate`（`StrykerMutateScope`＝照合の行 `stryker-mutate-globs-match-files` と同じ読み方）で決め、範囲の外のファイルは数えない（Stryker 5 は全部の変異をコンパイルしてから範囲で印を付けるので、範囲の外のファイルにも CompileError・除外の Ignored が残る）。
  - Safe Mode と Dubious は JSON に書かれないので、ログ（`-L` のファイル）から読む（Safe Mode は「An unidentified mutation in {ファイル}」の直後の「Safe Mode! … in {メソッド}」の組・Dubious は「marking as Dubious」の行のテストの ID）。
  - 入口は環境変数が無ければ何もしない（普段の実行では 1 件の合格。xunit の Explicit は普段の実行でスキップに数えられ、`dotnet test` 越しに `--explicit only` が効かないので使わない）。前回の要約はキャッシュが 7 日使われないと消えるので、週 1 回の範囲は「前回なし」になり得る。
- 変異の数だけを数えるときは、テスト 1 件だけの小さなテストのプロジェクトを参照させると、初回のテスト実行がほぼ 0 秒になり、全件の負荷なしで 1 本 30〜50 秒で数えられる（変異の数・CompileError・Safe Mode はテストに依らない）。
- ガード：`ParityTests`（行 `stryker-tests-only-solution-projects`〔2 本のソリューション〕・`stryker-mutate-globs-match-files`・`stryker-mutate-scopes-cover-each-file-once`・`stryker-sync-planner-files-run-with-integration`・`stryker-configs-report-only`・`mutation-targets-match-stryker-configs`〔休止の一覧を含む〕・`stryker-docker-fixtures-honor-skip`・`mutation-script-variables-match-test-constants`・`mutation-script-test-namespaces-exist`・`mutation-script-excluded-test-classes-exist`・`mutation-actions-pinned-like-other-workflows`・`mutation-actions-pinned-by-sha`・`workflow-test-telemetry-opt-out`）と `WorkflowGuardTests` の `Mutation_*` 5 件（トリガーと 2 つの cron と名指しの範囲の入力 `target`〔環境変数で受け、形を確かめ、run に式で埋めない〕・読み取り専用と取り消さない組〔名指しの範囲も別の組〕・明示の時間の上限・tool restore の Stryker を起動スクリプトから範囲の設定と並列度 4 で呼び点数で赤にせず結果を残す〔どのワークフローにも起動スクリプトの表の変数を書かない〕〔ci.yml の build-and-test は QuickER.Tests の全件の後に `-TestsOnly` の provider-sync-selection の手順をちょうど 1 つ持ち、pwsh・TEMP はランナーの一時領域・`continue-on-error` なし〕・前回の要約を戻し要約して次へ渡す）と `MutationScript_*`（起動スクリプトを偽の dotnet で動かす：範囲ごとの行で、範囲のソリューションの写しを作ってからルートで呼ぶ・引数・写しのパスが実在のプロジェクトを指す・成否に依らず写しを消す・失敗を伝える・写しの名前が .gitignore にある・表の変数を Stryker の間だけ立て外し呼び出し元の環境へ戻す〔呼び出し元の厳格モードを Stryker から隠す・種の数を上書きする〕・`run-environment.json` の中身・無い範囲は呼ぶ前に断り環境を変えない・`-TestsOnly` の行は写しを作らずに表のプロジェクトを `--filter` なしの `--no-build` で流し（表の変数の絞り込みが効く）、変数・戻し・失敗の伝達・実行の環境は Stryker の行と同じ・表に流すテストの無い範囲を `-TestsOnly` で呼ぶと dotnet を呼ばずに断る・呼び出しごとの結果を並べた行で、テストのサーバーを起動できなかった行をログへ足して失敗した Stryker だけを 1 回呼び直し〔その行を足していない失敗・ほかの理由のテストの発見の失敗・テストを見つけた行・テストを 0 件と数えた行・前からログにある行・成功・`-TestsOnly`・2 回目の失敗は呼び直さない〕、呼び直しも同じ引数・写し・表の変数で、警告と `testServerStartRetries` を残す）・`parity:stryker-tests-only-solution-projects`・`parity:stryker-mutate-globs-match-files`・`parity:stryker-configs-report-only`・`parity:mutation-targets-match-stryker-configs`・`parity:stryker-docker-fixtures-honor-skip`・`parity:mutation-script-variables-match-test-constants`・`parity:mutation-script-test-namespaces-exist`・`parity:mutation-script-excluded-test-classes-exist`・`parity:stryker-mutate-scopes-cover-each-file-once`・`parity:stryker-sync-planner-files-run-with-integration`・`WorkflowGuardTests.Mutation_RunsOnlyOnScheduleAndDispatch`・`rule:mutation-safe-mode-jump-guards`。期待の変数の値と、呼び出しの回数・成否・呼び直しの記録は、スクリプトから読まずテストに書く。要約の数え方は `MutationSummaryTests` の決まった形の行（単位ごとの数とスコア・いちばん深い単位・ランナーのチェックアウトのパス・Safe Mode・範囲の外・範囲の除外・Dubious・前回からの増減・前回なし・static の変異・カバレッジの取得の時間切れ・実行の環境・実行の環境なし・除いたクラスの行 `mutation-summary-run-environment-excluded-test-classes`・呼び直しの行 `mutation-summary-test-server-start-retry`・テストの型の初期化の失敗の行 `mutation-summary-test-type-initializer-failures`）。どれも一時的に壊して赤になることを確かめた（.slnx からプロジェクトを 1 つ消す・mutate のファイル名を変える・break を 50 にする・範囲の一覧から 1 つ消す・cron を変える・取り消す・時間の上限を消す・env を消す・`--break-at` を足す・`dotnet tool install` に替える・ワークフローから `dotnet stryker` を直に呼ぶ・並列度 4 を外す・スクリプトの写しの後片付け／`../` の書き換え／終了コードの確認／ルートへの移動／並列度・ログ・写しの引数を外す・.gitignore の行を消す）。2026-11-09 に足した分も同じく確かめた（フィクスチャの `SkipReason` の呼び出しを外す・表の変数の名前を変える・厳格モードを外さない・環境を戻さない・`run-environment.json` を書かない・範囲のソリューションを取り違える・ワークフローに `QUICKER_SKIP_DOCKER` を書く・休止中の範囲を一覧へ戻す・休止の一覧に存在しない名前を足す・2 本目のソリューションから Integration を消す・要約の static の数え方と取得の時間切れの名前の引き当てを外す）。`-TestsOnly` も同じく確かめた（ci.yml の手順を消す・スイッチを外す・`continue-on-error` を足す・スクリプトでスイッチの枝だけ変数を立てない／戻さない／終了コードを見ない・絞り込みを取り違える・表に流すテストの無い範囲を断らない）。流すテストの絞り込みも同じく確かめた（表の名前空間を存在しない名前にする・添字を進めない・`-TestsOnly` に `--filter` を戻す・ワークフローに `commandLineOptions__` の変数を書く・要約の注記を出さない、のどれも赤。2026-11-29）。Model の範囲の絞り込みも同じく確かめた（複数行の名前空間の並びから 1 つ消す〔最低数で赤〕・存在しない名前空間にする・存在しない除くクラスにする・添字を進めない・除くクラスの前置きを外す〔立てず外さない〕・古い除くクラスを外さない・表から model-entity の行を消す・要約の除いたクラスの注記を出さない・照合の行の正規表現を 1 行の読みに戻す、のどれも赤。2026-12-10）。Provider の範囲の絞り込みも同じく確かめた（範囲の名前空間を 1 つ消す〔最低数で赤〕・範囲の除くクラスを空にする〔最低数で赤〕・存在しない名前空間・除くクラスにする・名前空間の順を入れ替える・表から範囲の行を消す・範囲に `TestProject` を足す〔`-TestsOnly` を断る行が赤〕、のどれも赤。2026-12-13）。テストのサーバーを起動できなかった呼び直しも同じく確かめた（探す文を `Number of tests found: 0 for project` に戻す・探す文を ERR の行の `Failed to discover tests in` に広げる・どの失敗でも呼び直す・回数の上限を外す・前後の行の数の比較を外す、のどれも赤。2026-12-14）。範囲の和が project のソースをちょうど 1 回ずつ覆うことは `stryker-mutate-scopes-cover-each-file-once` が照合する（2026-11-15 に、Model の表と列の範囲から `Column.cs` を外す〔漏れ〕・残りから `Entity.cs` の除外を消す〔重なり〕の両方で赤になることを確かめた。2026-11-29 に、休止中の範囲を数えない〔`CanonicalTypeToken.cs` が漏れ〕・休止中の範囲のファイルを型の表記の範囲にも足す〔重なり〕の両方で赤になることを確かめた）。型のトークンの休止と名指しの範囲の入力も同じく確かめた（休止の一覧から外す・休止中の範囲を weekly の一覧へ戻す・名指しの値を run に式で埋める・形の確かめを消す・入力の `type: string` を消す・同時実行の組から名指しの範囲を外す、のどれも赤。2026-11-29）。予定の時刻は `WorkflowGuardTests` の cron の定数が固定する。

## 種の指紋

- 指紋の要約は機械の環境に依らない：記録は日本語・日本時間の機械で作り、CI は英語・UTC で動く。両アセンブリの指紋のドリフトテストは `SeedFingerprint.Compute` を通し、要約を `SeedSummary.UnderInvariantCulture`（要約を作る間だけ CurrentCulture と CurrentUICulture をインバリアントにする）の中で作る。差分の説明のような resx の文が入っても言語で変わらない。
- ガード：両アセンブリの `EngineSummaryEnvironmentTests`（共有の部品は `SummaryEnvironmentGuard`）。ドリフトテストのクラスに置かない（`CultureInvariantGenerationTests` がドリフトテストのクラスの引数の無いテストを流し直すため）。
  - `Summary_DoesNotDependOnCulture`：全エンジンの先頭 10 種の要約を、外側のカルチャを ja-JP と en-US に切り替えて作り、一致を表明する。切り替わったカルチャの名前も表明する（ICU の無い環境で比べたつもりにならない）。
  - `Summary_HasNoUtcOffset`：要約に日時の時差（時刻の秒・小数秒の直後の `[+-]hh:mm`）が無い。タイムゾーンはプロセスの中で切り替えられないので、赤になるのは時差のある機械だけ。時刻の直後に限るのは、負の TimeSpan（`TimeSpan:-00:00:00.0000010`）を時差と取り違えないため。自己検査は `EngineSummaryEnvironmentTests.UtcOffsetGuard_FlagsOnlyOffsetsOfDates`（負の TimeSpan と要約が書いた DateTimeOffset は通し、往復の書式の Local の日時と DateTimeOffset の時差は名指しする）。
  - `SeedFingerprintTests` の Local の日時と `UnderInvariantCulture` の 2 件。
  - mutation 実証済み。

## 影響の地図

src のどこを、どのテストのエンジン・表・規則が守っているかを引く地図。生成物 `tests/QuickER.Tests/TestSupport/impact-map.md`（手で直さない・eol=lf）として置き、宣言から作り直した内容と照合する。

- 単位：src のプロジェクト（csproj を持つ src の直下のフォルダ）と、その直下のフォルダのうち手で書いたソース（`.cs`〔`*.Designer.cs`・`*.g.cs` を除く〕か `.scriban`）を持つもの（`ImpactUnits.Enumerate`）。
  - `Resources/`（生成の Designer.cs と resx だけ）・`Themes/`（XAML だけ）は単位にしない。
  - src にファイルを足しただけでは単位も地図も変わらない。変わるのは、プロジェクト・直下のフォルダ・宣言を足したとき。
- 守りの名前（P4-4・P4-5 が参照する）：エンジンの部分は `{エンジンの ID}/{部分}`（例 `Dialect/DdlText`）、単体の表は `table:{名前}`、ソースの規則は `rule:{Id}`、照合の表は `parity:{Id}`、英語の文言の表は `english:{Id}`、必須の文言の表は `phrase:{Id}`。形の正本は `ProtectionNames`（`Engines/ImpactMap.cs`）の 1 か所で、地図・台帳の検査・CLAUDE.md の照合が同じものを使う。規則・照合・文言の表の行は、範囲を src の中に絞った規則が「守りの一覧」に、ほかは「横断の守り」に、どれも同じ名前の形で全部載る。
- 出どころ（手で書いた対応表を正本にしない。集めるのは `ImpactMapSources`）：
  - エンジンの台帳の `EngineDescriptor.Covers`。
  - 単体の表の台帳 `TableRegistry`（エンジンの台帳に載らない、決まった形の行の表。`TableDescriptor`）。宣言は台帳の 1 ファイルにまとめ、表のファイルには置かない（表のファイルは行を足す区切りが並行して直すので、同じファイルに置くとぶつかる）。
  - ソースの規則の範囲（`SourceRule.Scope`）。
  - Integration の台帳の写し `tests/QuickER.Tests.Integration/protection-registry.json`（QuickER.Tests は Integration を参照できないため。`ProtectionSnapshot`）。
- 単位の守りに数える範囲は、src のプロジェクトの中（`src/` の下）を指すものだけ。
  - Guard の部分の Covers（`src`・`tests`・`docs` など）と、`src` 全体か src の外を走査する規則・照合と文言の表の行は、地図の「横断の守り」の節に出し、単位の守りに数えない。数えると全単位が守りありになり、照合が空になる（最初の生成で実際に全単位が「全体」になった）。
  - 範囲を src の中に絞った規則（範囲の根が `src/` の下か、明示のファイルがすべて `src/` の下か、`src` を根にして読む領域〔`SourceScope.Within`〕を限ったもの＝領域の接頭辞で始まるプロジェクトを守る）は単位の守りに数える。`src/QuickER.Gui.Common` はエンジン・表を持たず、この規則 3 本だけで「一部」になっている。
  - 根を src のプロジェクトの中に置いて読む領域を限った範囲（`SourceScope.Under("src/QuickER.Provider").Within("SyncPlanner.cs").Within("Sync/")` の形）は、根の全体ではなく、その領域のファイル・フォルダだけを守りの範囲にする（`ImpactMapSources.RuleProtection`）。領域は実在するファイルかフォルダのパスで書く（接頭辞の一部だけを書くと、存在しない範囲として照合が赤にする）。地図は生成物なので、読み方を変えると `ImpactMapDriftTests` が赤になる。
  - 範囲が単位そのものか祖先なら「全体」、単位の中のファイル・フォルダだけなら「一部」。
- 地図に数を入れない（シナリオの数・ファイルの数・テストの数）。行やファイルを足すたびに地図が変わるのを避ける。守りの無い領域の手書きのテストの数は、照合のテストの出力に書く。
- 行 Id の接頭辞は地図に載せない。
  - テストのソースの文字列リテラルから読むと、値のデータ（`alice`・`ffffffff` など）まで拾い、行やデータを足すたびに地図が変わる。
  - 台帳のソースは partial の本体だけを書き、部分ファイル（`DialectDdlRows.Names.cs` など）を書かないことがあり、判定の部品をフォルダで書くこともある（`CodeGen.CSharp/CodegenConfig/Judges`）。そのため登録の照合・行 Id の持ち主は、同じフォルダの `{名前}.*.cs` とフォルダの下の C# のソースまで広げたソースで読む（`ImpactMapSources.ExpandPartials`）。
  - 表の行の名前は「守りの名前＋行 Id」（例 `Dialect/DdlText` の行 `ddl-*-trimmed-table`）。行 Id がその守りのものかは `ImpactMapSources.OwnsRowId`（守りの広げたソースの本文だけに CLAUDE.md の照合と同じ判定 `ClaudeMdReferenceTests.RowIdExists` を当てる）の 1 か所が決める。CLAUDE.md 群が地図の名前に続けて書いた行 Id は、`ClaudeMdReferenceTests.MapNames_ExistInImpactMap` がこれを呼んで照合する。テストのクラスの名前に続けて書いた行 Id も、そのクラスを宣言するファイルを含む守りごとにこれを呼ぶ（どれかの守りが持てば合格・守りに属さないクラスは宣言するファイルだけ。`tests/QuickER.Tests/Docs/CLAUDE.md`「CLAUDE.md の照合」）。
- エンジンの部分のテストのソースには、その部分の行を流すテストのクラスのファイルだけを書く（同じエンジンの部分どうしで共有するのは次元表・実行と判定の部品）。例：生成の構成のエンジンは、網羅の配列（Errors・Success）に `CodegenMatrixTests.cs`、決まった行（Cases）に `CodegenCases.cs`（行の表）と `CodegenCaseTests.cs` を書く。テストのクラスがどの守りのものかを地図で引けるようにするため（CLAUDE.md の「ガード：」が地図の名前で書けるのは、そのクラスが 1 つの守りにだけ属するとき）。
- 変異テストの結果を領域ごとにまとめるときは、`ImpactMap.UnitOf`（パスの属するいちばん深い単位）と `ImpactMap.ProtectionsOf`（パスを範囲に含む守り）で引くか、地図の「範囲の表」をパスの最長一致で読む。夜間の変異テストの要約（`MutationSummaries`）は `ImpactMapSources.Build` の地図の `UnitOf` を使う（「変異テスト（Stryker.NET）」）。
- 守りの無い領域：`ImpactMapDeclarations.Unprotected`（単位・分類・理由）。
  - 分類は Pending（エンジン・表で埋める候補）と Accepted（エンジン・表で守る対象でないと判断したもの）。理由は因子の棚卸しと同じ判定（`FactorInventoryGuard.IsVagueReason`＝仮置きの文か 10 文字未満を断る）。
  - プロジェクトを載せたら、その下のフォルダは書かない。
  - 地図は、ミラーのフォルダ（`src/QuickER.X/Y` → `tests/QuickER.Tests/X/Y`）に、どの守りのソースでもないテストがあれば「単体の手書きのテストだけ」、無ければ「無い」と書く（本当に守りが無いのか、手書きのテストしか無いのかを分ける）。
- 照合：src のすべての単位が、どれかの守りの範囲にあるか、理由つきの守りの無い領域にあるかのちょうど一方（`ImpactMapGuard`・因子の棚卸しと同じ形）。
  - 赤にする問題：宣言の無い単位（新しいプロジェクト・直下のフォルダを足すと赤）・守りと守りの無い領域の両方にある単位・存在しないパスや単位でないパスの宣言・宣言の重複・プロジェクトごと載せた単位の下のフォルダの重ね書き・空か具体的でない理由・知らない分類・守りの名前の重複・存在しない範囲・src のプロジェクトの中を指さない範囲。
  - 決まった形の行の表（`ScenarioTable<T>`）を使うテストのソースは、エンジンの部分のソースか単体の表の台帳に入れる。使うかどうかは総称の型の名前の節で数え（`ImpactMapSources.UsesScenarioTable`・条件コンパイルのどの分岐も読む）、コメント・XmlDoc・文字列の中の綴りは数えない。登録しなくてよいソースは理由つきの一覧（`ImpactMapSources.ScenarioTableExemptions`）で、2 方向で照合する。
- 書き直し：生成フィクスチャと同じ環境変数 `QUICKER_REGEN_FIXTURES`。変数の名前・読み方・案内のコマンドの正本は `RegenerationRequest`（`TestSupport/Engines/GeneratedTextFile.cs`）。生成物の照合と書き直しは `GeneratedTextFile.Verify`。
  - Integration の台帳（エンジン・単体の表）を変えたら、先に Integration の写しを、続けて地図を書き直す（`tests/QuickER.Tests/GeneratedFixture/CLAUDE.md`「同じコマンドで書き直すもの」）。写しを書き直し忘れると Integration の `ProtectionSnapshotDriftTests` が赤になる（Integration だけを流す ubuntu のジョブでも捕まる）。
  - ほかの区切りのマージで台帳・規則が変わると地図も変わる。マージの後に書き直してそろえる。書き直しは承認であって検証ではない（地図の差分で守りの範囲の変化を確かめる）。
- ガード：`ImpactMapGuardTests.EveryUnit_IsProtectedOrDeclaredUnprotected`・`ImpactMapGuardTests.ScenarioTableSources_AreRegistered`・`ImpactMapDriftTests`・Integration の `ProtectionSnapshotDriftTests`・両アセンブリの `EngineRegistryTests.TableRegistry_IsWellFormed`。自己検査は `ImpactMapTests`（照合の問題の形ごとの行・単位の列挙・表の型の使い方の判定）と `EngineRegistryChecksTests.TableProblems_AreNamed`。

## 単発のテストの報告

単発のテストの増え方を CI で見える化する（P4-5）。赤にしない。

- 単発のテスト：`tests/QuickER.Tests` と `tests/QuickER.Tests.Integration` の C# のソース（`bin` / `obj` を除く）のうち、影響の地図のどの守りのテストのソースにも入らないファイルの `[Fact]` / `[Theory]` のメソッド（数えるのは `OneOffTestCensus`）。
  - 守りのテストのソースは地図と同じ関数で決める：`ImpactMapSources.Protections` の各守り（Integration の守りは写し `protection-registry.json`）を `ImpactMapSources.ExpandPartials` で広げたもの。写しを作らない。
  - テストの土台の自己検査（`ImpactMapSources.ScenarioTableExemptions`＝表の型・変異テストの要約・この報告の自己検査と入口）は数えない。
  - メソッドで数える（Theory のケースは数えない＝ビルドだけで決まる数）。属性の名前の最後の部分が Fact・FactAttribute・Theory・TheoryAttribute のメソッドを、条件コンパイルのどの分岐も読んで数える（コメント・文字列の中の綴りは数えない）。
  - 数の大半は単発になる（2026-11 で単発 3,380・守りのソースのメソッド 268）。エンジンは少ないメソッドに多くの行を載せるため。見るのは合計でなく増減。
  - 漏れる例：エンジンのソースのファイルへ足した手書きの `[Fact]` は、ファイルごと守りのソースなので数えない。入りすぎる例：テストの土台の自己検査（TestSupport 直下）・生成フィクスチャのドリフトテスト・Integration の「共通基底＋派生」のランタイムテスト・Docs のガードは数える（地図の守りの外なので、地図へ載せれば減る）。
- CI：ci.yml の build-and-test が、ビルドの後・テストの前に 3 つの手順を持つ。
  - 基点の数を `actions/cache/restore` で戻す（パス `${{ runner.temp }}/oneoff-tests`・鍵 `oneoff-tests-<基点>`）。基点は PR が向き先の先端（`github.event.pull_request.base.sha`＝チェックアウトしたマージのコミットの第 1 親なので、比べると PR の変更だけになる）、main への push が直前のコミット（`github.event.before`）。
  - 入口 `OneOffTestCensusTests.WriteSummary_FromEnvironment` を `dotnet test --no-build --filter` で呼ぶ（環境変数 `QUICKER_ONEOFF_DIR`・`QUICKER_ONEOFF_COMMIT`・`QUICKER_ONEOFF_BASE_COMMIT`。無ければ何もしない＝普段の実行では 1 件の合格）。基点の `census.json` と比べた報告を Step Summary と `summary.md` に書き、今回の数で `census.json` を置き換える。
  - main への push のときだけ `actions/cache/save`（鍵 `oneoff-tests-<このコミット>`）。PR の数は main から読めないので残さない。
- 報告の順：比べた基点 → 増えたファイル（基点・今回・増減。上限 20 で残りは件数）と増えたフォルダ（`tests/{プロジェクト}/{直下のフォルダ}`）→ 減ったファイルとフォルダ → 合計（Fact / Theory・守りのソースのメソッド・増減）。
- 基点の数が無いとき：キャッシュは 7 日使われないと消え、そのコミットで CI が走らないこともある（paths-ignore）。戻しは前置きの鍵 `oneoff-tests-` でいちばん新しい数を戻し、報告は「近似（比べたコミット）」と書く。それも無ければ「なし」と書いて合計だけを出す。
- 赤にしない：入口は数で表明しない（大きく増えても報告するだけ）。赤になるのは数えられないとき（地図を作れない・ソースを読めない・基点の JSON が壊れている）だけで、手順に `continue-on-error` を付けない。
- 時間：手元（24 論理コア）で手順 1 つ 24 秒前後（`dotnet test` の起動と探索が 12 秒・数えが 12 秒）。
- ガード：`WorkflowGuardTests.OneOffTests_ReportedWithoutFailingOnCounts`（手順の順・入口の絞り込み・環境変数・戻しと保存のパスと鍵・保存は push だけ・同じ版の SHA 固定・`continue-on-error` と `--ignore-exit-code` が無い）と `OneOffTestCensusTests` の決まった形の行（Fact / Theory の数え方・両プロジェクト・部分ファイルとフォルダの宣言・条件コンパイル・bin / obj と数えないファイル・増えたものを合計より先に書く・近似の基点・基点なし・大きく増えても報告だけ＝行 `oneoff-report-large-increase-only-reports`）。数え方を壊すと赤になることを確かめた（`TheoryAttribute` を読まない・守りのソースを単発に数える・壊れた基点の JSON で入口が赤）。

## スレッドプールで届く通知を待つテスト

- スレッドプールで届く仕事の効果を上限つきで待つテストのクラスは `[Collection(TestSupport.ThreadPoolDeliveryTestCollection.Name)]` に入れる（`DisableParallelization`＝並列のテストが全部終わってから単独で走る）。同じく単独で走る `WindowActivationTestCollection` に入っているクラスは移さなくてよい（クラスは 1 つのコレクションにしか入れず、スレッドプールを分け合わない効き目は同じ）。
  - 対象：実際の外部変更の監視（`DocumentFileWatcher`）を作るテスト・単一インスタンスのアクティブ化の合図（`SingleInstanceGuard.ListenForActivation`＝名前付きイベントの待ちのコールバックはワーカーのキューに積まれる）を待つテスト・エンジンの破棄（`EngineShutdown.DisposeAll`＝`Task.Run`。ダイアログの `ForceClose` と VM の `ShutdownEngines` も通る）の効果を待つテスト。
  - 2026-12-02 の 0.6.0 の公開の前のテスト（2 つのテストのプロジェクトを同時に流していた）で、`EngineShutdownTests.DisposeAll_DisposesEveryEngine_IgnoringNull` が 5 秒の上限の間に破棄が 1 回も始まらず（`DisposeCount` が 0）、`AiChatDialogForceCloseTests.ForceClose_DisposesEngines` が 30 秒の待ちを足しても 33 秒の間に始まらず、`SingleInstanceGuardTests.SecondAcquire_SignalsExistingInstance` の合図が 5 秒届かなかった。手元では、長く止まるスレッドプールの仕事を積み CPU を使い切る負荷の下で、3 つとも同じ形で赤になり、単独のコレクションに入れると緑になる（一時の探針で確かめた）。
  - 製品の破棄の上限（`DisposeAll` の引数・`ForceClose` の 3 秒）は、アプリの終了を止めないための待ちの上限で、破棄が終わることの約束ではない。上限もテストの待ちも伸ばさない。
  - 表のクラス（チャット・モック生成のダイアログの表）の行は並列のまま残し、規則の範囲の除外に理由を書く（破棄の上限に 60 秒を渡して製品の中で完了を待つ行と、ハングの行がほかのエンジンの破棄の合図を 10 秒待つ同じ形の行。赤になったら表のクラスを単独へ移す）。
  - 監視の通知は、FS の通知の処理・デバウンスのタイマ・照合のどれもスレッドプールの空きを待つ。並列の全件実行と変異テストの初回のテストの実行では、ほかのテストがスレッドプールを埋めて通知を運ぶ仕事が数十秒待たされ、30 秒の上限を割って時々落ちた（2026-11-16 に CI で `Suspend_SuppressesEvents`、変異テストの初回で `RapidWrites_AreCoalescedByDebounce` が、どちらも照合が 1 回も走らない形で落ちた。同じ実行で、スレッドプールの仕事 1 つを待つだけの行が 13 秒かかっていた）。
  - 製品は通知が届くまでの時間の上限を約束していないので、上限は伸ばさず、スレッドプールを分け合わない形で流す。
  - 上限を割ったときは、スレッドプールのスレッド数・積まれた仕事の数・仕事 1 つの待ち、監視器の状態、ファイルを照合と同じ開き方で読めるかを表明の理由に添える（`DocumentFileWatcherTests` の `AssertEventually`）。材料は上限を割ったときだけ組み立て、取得の失敗は文字列にして元の表明の失敗を残す。次に落ちたとき、スレッドプールの待ち・読み取りの失敗・製品のどれかを 1 回で見分けるため。
  - ガード：`SourceRuleTests` の規則 `thread-pool-delivery-collection`（目印 `new DocumentFileWatcher(`・`ListenForActivation(`・`EngineShutdown.DisposeAll(`・`.ForceClose()`・`ShutdownEngines(` のどれかを含むテストのソースに、ThreadPoolDelivery か WindowActivation の属性が付いていることを全数検査する。文字列で読むので、コメントでの言及も数える。効果を上限つきで待たないファイルと上の表の行のファイルは、理由つきで範囲から外す）と空振り止めの `thread-pool-delivery-markers`（目印ごとに既知のテストを 1 つ）・`rule:thread-pool-delivery-collection`・`rule:thread-pool-delivery-markers`。自己検査の行 `thread-pool-delivery-collection-forms`・`thread-pool-delivery-markers-forms`・`thread-pool-delivery-markers-inactive-branch`。mutation 実証済み（クラスの属性を外すと赤）。

## GUI テストの土台

- キーボードフォーカス・流したキー入力・ウィンドウの Activated / Deactivated に結果が左右される GUI テストのクラスは `[Collection(TestSupport.WindowActivationTestCollection.Name)]` に入れる（`DisableParallelization`＝並列のテストが全部終わってから単独で走る）。
  - 並列で流すと、ほかのテストが表示したウィンドウにアクティブを奪われ、フォーカスが入らない・Space の判断が変わる形で、全件実行でだけ時々落ちる（単独では合格するので原因に気付けない）。
  - 守る側だけを入れれば足りる（奪う側を入れる必要はない）。ShowActivated=false で表示するだけでフォーカスに触らないテストは入れない。
  - ガード：`SourceRuleTests` の規則 `window-activation-collection` が、目印の API（`IsKeyboardFocus…`・`Keyboard.PrimaryDevice`・`Keyboard.Focus(`・`MoveFocus(`・`Deactivated`）を使うテストソースに属性が付いていることを全数検査する。
- GUI テストが失敗した瞬間の状態は `TestSupport.GuiFailureDiagnostics` が書き出す（全件実行でだけまれに落ちる GUI テストの原因を測るためで、結果は変えない）。
  - `WpfApplicationTestSupport.RunSta` / `RunInIsolatedWindow` が本体を `catch (Exception ex) when (GuiFailureDiagnostics.Capture(ex))` の層で囲む。フィルターは例外処理の 1 回目の走査で、テストがウィンドウを閉じる finally より前に、所有するスレッドで動く。
  - **`Capture` は必ず false を返し、例外を外へ出さない**。true を返すとこの catch が元の失敗を飲み込み、投げると元の失敗が別の例外に置き換わる。区画ごと・出力先ごとに失敗を受け止め「記録に失敗」と書く。
  - 違反を例外にせず値で返し、窓を閉じた後にまとめて表明するエンジン（入力の列のエンジン）は、例外フィルターを通らない（フィルターだけに頼ると、そのエンジンの失敗は 1 件も記録されない）。そのエンジンは違反を見つけた瞬間（後始末の前）に `CaptureViolation` で状態を取って違反に持たせ、既知の失敗の一覧と照合した後、赤にする失敗（新しい失敗・理由の食い違い）の記録だけを `Publish` で出力先へ書く（既知の失敗は毎回起きるので書くと記録が埋もれる）。`CaptureViolation` も例外を出さない。
  - 書き出すもの：入力（フォーカス・キャプチャ・左右中のボタンの状態＝WPF の `Mouse.LeftButton` などと実際の `GetAsyncKeyState` の両方・修飾キーの状態＝WPF の `Keyboard.Modifiers` とスレッドのキーの状態の表と実際の `GetAsyncKeyState` の 3 つ〔`GuiFailureDiagnostics.ModifierKeysState`。合成のキーが `KeyBinding` を素通りした失敗で、どの層に修飾キーが入っていたかを見分ける〕・利用者の最後の入力からの時間＝`GetLastInputInfo`）、`Track` したウィンドウ、前面のウィンドウ、Win32 から届いた入力（`InputManager.PreProcessInput` で見た生の報告の件数と直前 30 件。テストが流す合成の入力は通らないので、利用者の本物の操作・アクティブの行き来・WPF 自身のマウスの同期だけが載る）、`CanvasViewportBehavior` / `DragBehavior` / `RubberBandBehavior` の静的フィールド（反射で全部）、イベントの時系列（`Track` したウィンドウのアクティブ〔その瞬間の前面の持ち主＝このプロセス・別のプロセスの名前・なしと、利用者の最後の入力からの時間と実際のボタンを添える〕・窓に届いた `WM_ACTIVATE`〔相手の窓＝このスレッドの窓・このプロセスの別のスレッドの窓・別のプロセスの名前・なし〕と `WM_ACTIVATEAPP`〔相手のスレッドの持ち主〕・キー・マウス・フォーカス・キャプチャの移り、前面のウィンドウの移り、エンジンが `Note` で書く手の区切り）、エンジンが渡す直前の手の状態。出力先はテストの出力・標準エラー・`%TEMP%\QuickER.Tests-gui-failure-state.log`。
  - アクティブの移りに添えるものは、フォーカスが外から消える失敗の原因の候補を、手の区切りを書かないテストでも見分けるためのもの：テストの窓が本当の前面になって利用者のクリックで前面を取り戻されたのか（前面の持ち主とボタン）、スレッドの中だけでアクティブだった窓が何に非アクティブにされたのか（`WM_ACTIVATE` / `WM_ACTIVATEAPP` の相手）、Windows が前面を渡す長い無操作（既定 200 秒）の後だったのか（最後の入力からの時間）。メモ欄のテスト（`PropertyPanelMemoEditTests`）が全件で 1 回、Focus の直後の非アクティブ化で落ちた（2026-11-15・原因は未確定）ため。
  - `WM_ACTIVATE` / `WM_ACTIVATEAPP` は窓の `HwndSource` の受け身のフック（`handled` を立てず 0 を返す）で読む。`Track` は表示の前に呼ばれるので、ハンドルができた時点（`SourceInitialized`）で張り、`Closed` で外す。前面やフォーカスを動かす呼び出しは持たない。
  - 前面のウィンドウが別のプロセスなら、タイトルを書かずプロセス名だけにする（利用者のほかのアプリのタイトルを %TEMP% のログや CI の出力へ残さない）。キーボードの生の報告は押したキーを書かない（同じ理由）。
  - `GuiFailureDiagnostics.cs` は目印の API を使うがテストを持たないので、`SourceRuleTests` の規則 `window-activation-collection` の範囲の除外に理由つきで載せる。
  - ガード：`GuiFailureDiagnosticsTests`（false を返す・区画が投げても false で例外を出さない・RunSta / RunInIsolatedWindow の失敗が元の例外のまま・閉じる前の状態と時系列・キャプチャの移り・アクティブの移りに添える前面の持ち主〔前面の取得を差し替えて別のプロセスとこのプロセスの両方。別のプロセスのタイトルを書かない〕と最後の入力からの時間と実際のボタン・同じスレッドの窓どうしの行き来の `WM_ACTIVATE` の相手の窓・`WM_ACTIVATEAPP` の相手〔窓のメッセージで作れないので記録の関数へ直に渡す〕・［入力］の最後の入力からの時間・［入力］の修飾キーの 3 つの層〔表の左 Ctrl を押下にして記録すると、WPF の見え方と表の列に出る〕・Win32 から届いた入力〔生の報告を反射で作って流す〕・前面の別のプロセスのタイトルを書かない・前面のウィンドウが無い環境〔CI のランナー〕でも実行の始めの前面の行を書く〔前面の取得を差し替えて 0 にする〕・`CaptureViolation` は区画が投げても例外を出さず要約と直前の手を書く）と `CanvasInputTests.Violation_IsRecordedBeforeCleanup`（手の列の違反と種の始めの違反の両方で、後始末の前の状態と直前の手が違反に付き、赤にする失敗の記録だけを書く）。mutation 実証済み（前面のタイトルは前面が別のプロセスのときだけ観測できる）。
- 合成のマウス・キーの入力を流すテスト（`InputManager.Current.ProcessInput`・作った `MouseButtonEventArgs` / `MouseEventArgs` / `MouseWheelEventArgs` / `KeyEventArgs` を流す）は、`TestSupport.PhysicalInputKeys.Isolate()` のスコープを持ち、入力を流す直前に `WaitAndPin()`（実際のボタンか修飾キーが押されている間は待ってから、キーの状態の表のボタンと修飾キーを「離れている」に固定）か `Pin()`（固定だけ。Space の押下と解放の間などメッセージを処理させたくない所）を呼ぶ。スコープは作るときに表のボタンと修飾キーを取り、破棄で戻す（表の読み書きは `TestSupport.PinnedInputKeyState`）。使うのは入力の列のエンジンのハーネス（`CanvasInputHarness`）・`CanvasViewportBehaviorSpaceKeyTests`（Space の押下の前は待って固定・ほかの入力の前は固定だけ）・`DragBehaviorTests`（カードの押下の直前に待って固定）・`ColumnGridDeleteKeyTests`（Delete の押下の前に待って固定・解放の前は固定だけ）。
  - 理由：WPF のコントロール（`ButtonBase` / `ToggleButton` の Space の解放・`DataGrid` のドラッグ選択・キャプチャを取った瞬間の擬似の移動）は、ビヘイビアと違って読み口の差し替え（`BehaviorInput`）を通らず、実際のボタンをスレッドのキーの状態の表（`GetKeyState`）から読む。全件の実行中に利用者がほかのアプリでクリックすると、その押下が表に入って合成の入力の結果が変わる（入力の列のエンジンが全件でだけ落ちた原因。本物のクリックを混ぜて 10 回中 6 回赤・表を押下にすると毎回同じ違反で再現した。Space で押せることを見るテストも、実行中にボタンが押されたままで落ちた＝`Mouse.LeftButton=Pressed`・`GetAsyncKeyState(VK_LBUTTON)` の最上位ビットが立ち、キャプチャがボタンに残る）。製品の不具合ではない。Enter は押下で Click するのでボタンを見ない。
  - 修飾キーも同じ表から読まれる：`Keyboard.Modifiers` は左右の Shift・Ctrl・Alt（0xA0〜0xA5）を表から読み、`KeyBinding` の照合（`KeyGesture.Matches`）は合成のキーでも修飾キーの一致を求める。全件の実行中に利用者がほかのアプリで Ctrl などを押していると、合成の Delete が修飾キーなしの束縛（列一覧の Delete）に一致せず素通りする（`ColumnGridDeleteKeyTests` が全件でだけ落ちた原因。記録の 3 件は、フォーカスが名前のセル・窓がアクティブのまま `PreviewKeyDown Delete` が処理されずに終わる同じ形。表の左右の修飾キーのどれかを押下に書くと 3 行とも決まって同じ形で落ち、総称の 0x10〜0x12 と Windows キーを押下に書いても落ちなかった）。
  - 動作：`PinnedInputKeyState.Release` は表の固定するキー（左・右・中・X1・X2 のボタンと、総称と左右の Shift・Ctrl・Alt）だけを「離れている」にし、ほかのキーには触らない。総称の修飾キーは WPF の読み口では読まれないが、Win32 の既定の処理が読むので一緒に固定する。Windows キーは修飾キーの束縛に入らないので固定しない。`Capture` で取った値へ `Saved.Restore` で戻す。
  - `Mouse.LeftButton` と合成の `MouseEventArgs.LeftButton` は、マウスがその窓でアクティブ（`Mouse.PrimaryDevice.ActiveSource` がある）の間だけ表を読み、アクティブでなければ表に依らず Released。`ButtonBase` は表を直接読む。
  - 表は書いたままにならない：Windows は実際のボタンが変わるとスレッドの表を実際の状態へ同期し直す。2026-11-14 の測定（補助が本物のクリックを打つ間に 5 ms おきに読む）では、1 回だけ書いて読み続けると実際の押下の 93%（271 回中 253 回）で表が押下を返し、読む直前に毎回書いても 9%（180 回中 17 回）が漏れた。だから先に待ち（押されていなければ待たない）、そのうえで入力を流すたびに直前で書く。それでも入力の途中で押されると漏れるので、入力の列のエンジンは違反の文に名指しする。
  - 固定の自己検査（`CanvasInputTests.MouseButtons_ArePinnedReleasedAndRestored`・`PhysicalInputKeysTests.Isolation_PinsButtonsForSyntheticSpaceAndRestores`）のうち、テストがキーの状態の表に書いた値を後で読む 2 つの部分は、`PhysicalInputKeys.RunWrittenTableCheck` を通す。書いた値の種類（文言）は `PhysicalInputKeys.TableCheck` の 2 つ。
    - 固定を外した対照（`TableCheck.PressedControl`。表に左ボタンの押下を書き、固定を外して流すと押下が WPF のコントロールに届くことを見る側）：流している途中に本物のクリックが入ると、Windows が表を同期し直して書いた押下が消え、押下が届かずに落ちる（区切り GF の再現で 10 回中 2 回）。押下が届けば、表の押下が消えていても合格（届いたなら乱れは結果に響いていない）。
    - 固定ありの本体の目印（`TableCheck.MarkerKey`。ボタンでないキー VK_F24＝`TableCheck.MarkerVirtualKey` を押下にして、固定と戻しがほかのキーに触らないことを見る）：目印は固定と戻しが書き直さないので、本体の途中で表が同期し直されると消えたまま読まれる。全件の裏でほかのアプリを動かしていた日に、左ボタンは戻ったのに目印だけが消えて 2 件とも落ちた（2026-11-25。ほかのアプリへのキー入力で表が同期し直されたものと推定）。目印が残っていることそのものを確かめるので、消えた回は合格にしない（呼び出し側が「目印が残った」を合格の条件に含める）。
    - 見分け方：テストが書いた値が、流した後に表から消えているかだけで決める（何が表を同期し直したかは決めつけない）。押下は破棄の前に読み（破棄は作る前の値を書き戻して消えた跡を隠す）、目印は破棄が書き直さないので破棄の後に読む。合格なら終わり、合格せず書いた値が残っていれば乱れなしの失敗として流し直さずに赤（外れた表明を失敗の文に添える）、合格せず書いた値が消えていれば外からの乱れとして名指しして流し直す。上限は `TableCheckAttemptLimit`（3 回）で、3 回とも乱れたら名指しの赤。目印の上限の文は「外からの乱れが続いたか、固定・戻しがボタンでないキーに触っている」の両方の読みを書く。ほかのアプリの上の入力は Win32 の報告としてテストの窓に届かず、`GetAsyncKeyState` を何点かで読むだけでは短い入力を取りこぼすので、表そのものを読む。
    - 流し直しは待ちの経過と同じ先（テストの出力と失敗の記録の時系列）へ書き（`ReportTableCheckRetry`）、流した回数は緑の回でもテストの出力へ書く。毎回、表に書く値（押下・目印）を書き直してから流す。固定ありの本体は目印が消えた回だけ流し直す（ほかの理由の失敗は 1 回で赤）。`CanvasInputTests` の対照のハーネスだけは本物のボタンを待たない（乱れは表で見分ける。待つと違反の文の乱れの名指しが変わる）。
    - 見分けられない形（どれも偽の赤の側か赤が遅れるだけで、本物の欠陥は隠さない）：
      - 対照：流している間に押して離し、終わり際にもう一度押していると、表は押下に見えるので、対照が落ちても乱れなしの失敗になる。
      - 目印：固定・戻しが目印まで消す欠陥は、1 回ごとには外からの乱れと同じに見え、流し直した後に上限で名指しの赤になる。目印は押下にしか置かないので、ボタンでないキーを押下にする欠陥は見えない。同期し直しが目印に及ばない乱れは乱れに数えず、そのとき左ボタンの表明が外れれば 1 回で赤になる（破棄の直後に表を読む「元へ戻す」の表明が、戻してから読むまでの間に乱れたときも同じ）。
    - ガード：`PhysicalInputKeysTests.WrittenTableCheck_RetriesOnlyWhenTheWrittenValueWasLost`（確かめの種類〔押下・目印〕ごとに 1 回の結果の並びを差し替え、書いた値が消えた回だけを流し直し・乱れなしの失敗は 1 回で赤〔外れた表明を文に添える〕・上限で名指しの赤・上限を超えて流さない）。mutation 実証済み（消えた回も乱れなしの失敗にすると両方の種類の行が、目印の文言を押下の文言と取り違えると目印の行が赤）。呼び出し側が「目印が残った」を合格の条件に含めることは、本物の表の同期し直しを作れないので行では見えず、一時的な改変で確かめた（目印を消すと 3 回流し直して名指しの赤・条件から目印を外すと目印を消しても緑・目印を残して左ボタンの表明だけを外すと 1 回で赤）。
  - 表で防げるのはボタンの状態だけ。前面とアクティブの乱れは、次の項（前面を取りに行かない）で入口を閉じ、すり抜けた分を入力の列のエンジンが違反の文に名指しする（流し直さない）。
  - 待ち方（`PhysicalInputKeys.WaitUntilReleased`）：左右のボタンと左右の Shift・Ctrl・Alt（`PhysicalInputKeys.WatchedKeys`）がどれも離されるまで約 30 ms ごとにメッセージを処理しながら待ち、待っている間は 5 秒ごと（`ReportInterval`）に経過をテストの出力と失敗の記録の時系列へ書く。止まったままを防ぐ安全の上限（`SafetyLimit`＝5 分。ボタンの固着・リモートデスクトップの状態の残りのためだけのもの）を過ぎたら、押されているボタン・修飾キーを名指しして失敗する（スキップしない）。CI（環境変数 `CI` か `GITHUB_ACTIONS` が `true`）では人が触らないので待たず、押されていればその場で名指しして失敗する。離されていれば 1 回読んで進むので、人が触らない回の結果と時間は変わらない。待つのは利用者が押している間だけ（ほかのアプリでの Ctrl+C などの短い押下なら、その押下の間だけ）。待ったことは黙らせない：スコープが待った回数と時間を数え（`WaitedCount`・`Waited`）、入力の列のエンジンは緑の回でもテストの出力へ書き、違反の文の「外からの乱れ」に足す。以前の上限 10 秒では、全件の最中に左ボタンを 10 秒以上押し続けると（ウィンドウのドラッグなど）名指しの赤になった（2026-11-14）。
  - ガード：`PhysicalInputKeysTests`（キーの状態・時計・待ち方・報告先を差し替え、押されている間は待って離されたら進む・離されていれば待たない・安全の上限より短い長押しは失敗せず 5 秒ごとに経過を書く・修飾キーの長押しも待って名指しする・待ちは左右のボタンと左右の修飾キーを名指しし Windows キー・総称・中ボタン・文字のキーは見ない・安全の上限で名指しして失敗する・CI では待たずに失敗する・スコープは実際に待った回数と時間だけを数える・本物の WPF のボタンとチェックボックスで、表の左ボタンを押下にしても固定すれば Space で押せ固定を外すと押せない〔自己検査が効いている〕・本物の KeyBinding で、表の左右の Shift・Ctrl・Alt のどれを押下にしても固定すれば修飾キーなしの Delete の束縛が一致し固定を外すと一致しない〔`PhysicalInputKeysTests.Isolation_PinsModifiersForKeyBindingAndRestores`〕・破棄で成功と例外の道とも表を戻し固定するキーでないキーに触らない）と `SourceRuleTests` の規則 `synthetic-input-isolation`（目印を含むのに `PhysicalInputKeys.Isolate(` を含まないテストのソースを赤にする。結果がボタンの状態にも修飾キーにも左右されないテスト〔`CanvasViewportBehaviorDetachTests`・`RubberBandBehaviorPressTests`・`MockGenerationDialogTests`・`GuiFailureDiagnosticsTests`〕は理由つきで範囲から外す）と空振り止めの `synthetic-input-markers`（既知の 4 つ。列一覧の Delete を含む）。入力を流す箇所ごとの固定の有無は、入力の途中の押下を作れないので機械では見分けられない（本物のクリックを混ぜる実行で確かめる）。mutation 実証済み。
- テストは窓の本当の前面を取りに行かない。`Window.Activate`（`SetForegroundWindow`）を呼ばず、窓をアクティブにするときは `TestSupport.TestWindowActivation.ActivateWithinThread`（`SetActiveWindow`＝窓を作ったスレッドの中のアクティブな窓だけを替える）を通す。
  - 理由：Windows は、利用者が `ForegroundLockTimeout`（既定 200 秒）より長く入力していないときと、呼び出し元がすでに前面のプロセスのときに `SetForegroundWindow` を通す。全件の実行の途中で利用者が離れると、テストの窓が本当の前面を取り、以後のテストの `Activate` も通り続ける。戻った利用者がほかのアプリをクリックした瞬間、その時点のテストの窓が非アクティブになってキーボードのフォーカスが消え、入力の列のエンジンが全件でだけ落ちた（2026-11-14 に 2 回。前面は notepad++・claude、1 回は実際の左ボタンが押された瞬間）。前面を取っている間は、利用者の本物のキー入力もテストの窓へ届く。
  - 普段のテストの窓は本当の前面でない（`Activate` は前面を取れず、スレッドの中のアクティブ化だけが起きる。Windows はキャプチャを取り消す＝`CancelCapture` が触らない回でも決まった数だけ届く）。`ActivateWithinThread` はこの振る舞いをいつも取る形で、入力の列のエンジンのアクティブの行き来の行で、窓のアクティブ化・非アクティブ化のイベントとフォーカスの並びが `Activate` と一致し、全行・全種の結果と件数も変わらないことを 2026-11-14 に測った。
  - すり抜けた分（利用者がテストの窓をクリックした・利用者の前面の窓が閉じて Windows がテストの窓を前面にした）は、入力の列のエンジンが違反の文に名指しする（「入力の列のエンジン」）。
  - ガード：`SourceRuleTests` の規則 `gui-test-foreground-activation`（tests/QuickER.Tests の引数の無い `Activate()` の呼び出し〔受け手なしも〕と `SetForegroundWindow` の宣言・呼び出しを構文木で数える。名前の違う `ActivateWithinThread`・`AllowSetForegroundWindow` と文字列・コメントは数えない＝自己検査の行 `gui-test-foreground-activation-forms`）と `TestWindowActivationTests`（2 つの窓の間でアクティブとフォーカスが行き来し、前面のウィンドウのプロセスが変わらない・表示していない窓は断る）・`rule:window-activation-collection`・`rule:window-activation-markers`・`rule:synthetic-input-isolation`・`rule:synthetic-input-markers`・`rule:gui-test-foreground-activation`。mutation 実証済み。

## 入力の列のエンジン

- `src/QuickER.Gui/Behaviors` のビヘイビア（`CanvasViewportBehavior`・`DragBehavior`・`RubberBandBehavior`・`DataGridRowReorderBehavior`）の振る舞いは、入力の列のエンジン `CanvasInputTests`（地図の名前 `DiagramEdit/CanvasInput`）が確かめる。本物の `MainWindow` へキーとマウスの手の列を流し、各手の後に不変条件 I1〜I10 を表明する。
  - I1 パンの間はボタン類が押されず切り替わらず入力されない・I2 パンの実行中は ScrollViewer がキャプチャを持ち続ける・I3 Space の持ち主とパン待機と実行中のカーソル・I4 操作の終わりに状態とキャプチャとカーソルが残らない・I5 パンの間の移動でカードが動かずラバーバンドが始まらない・I6 履歴の積み方と外部の取り消し・I7 ラバーバンドと並べ替えのドラッグは今の押下からだけ始まる・I8 ズーム・I9 押していないときのカードの上のカーソル・I10 押下の後の選択。
  - I10 は押下の前の選択と、押下の時・解放の時の Ctrl から期待を組む（`CanvasInputHarness.CheckSelection`。選択の処理は写さない）。余白の押下でラバーバンドが成立したら、押下の時に Ctrl があれば「前の選択 ∪ 触れた表」、無ければ「触れた表」（触れた表は解放の直前の VM の矩形とカードの外接矩形の重なりで決め、辺の接触も含める）。余白のクリックは押下の時に Ctrl があれば選択を変えず、無ければ全部外す。カードのクリックは解放の時に Ctrl があればその表の選択を切り替え、無ければその表だけ。カードのドラッグは選択を変えない。パン待機・押下の間の Space・Delete・外部の取り消し・キャンバスの外への移動などが重なった押下では表明しない。表明した枝は `RequiredExercises` が照合する。
  - I1 の例外は 2 つだけ。
    - キーボードで移ったボタンがキャプチャを持ったまま始まった押下（WPF の `ButtonBase` は Space の押下でキャプチャを取り、解放で Click する。詳細は `src/QuickER.Gui/Behaviors/CLAUDE.md`「Space のパンは、キーボードで移ったボタン類の Space を横取りしない」）。
    - その押下が Space 以外のキー（Tab・Ctrl・Delete）で取り消され、IsPressed が戻るだけの変化（`CanvasInputHarness.IsCancelledControlPress`）。ボタン自身の押下で、モデルが取り消しを言い、Click も切り替えも起きていないときだけ。自己検査は `CanvasInputTests.CancelledControlPressException_IsNarrow`。
- ファイル：手と仕様のモデル `CanvasInputSteps.cs`（`CanvasInputModel`＝Space の持ち主・フォーカス・押下の状態を窓なしで決める）、乱数の手の列 `CanvasInputGenerator.cs`、手を流して表明するハーネス `CanvasInputHarness.cs`、決まった形の行と網羅の行 `CanvasInputRows.cs`、次元表と一覧 `CanvasInputDimensions.cs`、既知の失敗 `CanvasInputKnownFailures.cs`（いずれも `tests/QuickER.Tests/Gui/Behaviors/`）。
- 本物で流すもの：
  - キーは `InputManager.ProcessInput` で流す（ウィンドウのトンネル・フォーカス要素・バブル・クラスハンドラ・KeyBinding・Tab のフォーカス移動まで製品と同じ経路）。自動リピートは `KeyEventArgs` の internal の `SetRepeat` を反射で立てる。
  - 文字入力は、Space の KeyDown がどこでも処理済みにならなかったときだけ `TextCompositionManager` で " " を流す（処理済みのキーからは WM_CHAR が生まれない、の写し）。
  - マウスは仮想のカーソルを持ち、キャプチャの要素か当たり判定の要素を発生元にしてプレビューを流し、処理済みでなければバブルを続けて流す（作った `MouseButtonEventArgs` を流しても WPF はバブルへ昇格させない）。
  - ビヘイビアが読むボタン・位置・修飾キーは `BehaviorInput.OverrideForTests` の差し替えで仮想の値を返す。ドラッグ＆ドロップは差し替えの `DoDragDrop` が OLE のループの代わりに落とし先へ `Drop` を流す。
  - アクティブの行き来は本物の窓の行き来（別のウィンドウをアクティブにして戻る）。前面は取りに行かず、同じスレッドの中だけで替える（`TestWindowActivation.ActivateWithinThread`・「GUI テストの土台」）。
  - 見えない場所への手は、ボタンを押していないとき（押下と、押していない移動）だけスクロールで見せる。押している間（ドラッグ・パン・ドラッグ＆ドロップ）の移動はスクロールさせない。
- 流さないもの：
  - `Mouse.DirectlyOver`・`IsMouseOver` の追跡、WPF のコントロールが自分で読む実際のボタンの状態（ボタンをマウスで押す手はフォーカスが移るところまで）、OLE のドラッグ＆ドロップのループ。
  - WPF のコントロールと `KeyBinding` の照合が読む実際のボタンと修飾キーは、ハーネスが共有のスコープ（`PhysicalInputKeys.Isolate`・「GUI テストの土台」）で、種の始めと手の始めに実際のボタンと修飾キーが離れるまで待ち、入力を流すたび（手の始めと、キー・マウスのボタン・移動・ホイール・落とし込みの直前）にキーの状態の表で「離れている」に固定し、破棄で作る前の値へ戻す（人が触らない状態がエンジンの前提で、利用者の押下を混ぜない）。仮想のボタン（押下〜解放の間の押下）をコントロールに見せる形にはしない（エンジンの意味が変わる）。自己検査は `CanvasInputTests.MouseButtons_ArePinnedReleasedAndRestored`（表を押下にしてから網羅の行を流し、固定ありは緑・固定なしは赤・種の始めと手ごとに実際のボタンが離れるまで待つ・実際のボタンが押されていた形は違反の文に名指し・成功・違反・例外の後に表を戻す・ほかのキーに触らない。固定なしの対照は途中で表の押下が消えた回を、固定ありの本体は途中で表の目印のキーが消えた回を、名指しして流し直す＝`PhysicalInputKeys.RunWrittenTableCheck`・「GUI テストの土台」。入力を送る箇所ごとの固定は、手の途中の押下を作れないので機械では見分けられず、本物のクリックを混ぜる実行で確かめる）。
  - 手の列の間に前面が別のプロセスのウィンドウへ移った・テストの窓がアクティブの行き来の手の外で非アクティブになった・実際のボタンか修飾キーが押されていた手・実際のボタンと修飾キーが離れるまで待った回があれば、違反の文に「外からの乱れ」として名指しする（署名には入れず、赤のまま・流し直さない。自己検査は `CanvasInputTests.Disturbance_IsNamedOnTheViolation`）。
    - 前面は手の区切り（`GuiFailureDiagnostics.Note`）で見るのに加え、違反の瞬間にも見直す（`GuiFailureDiagnostics.ObserveForeground`。最後の手の区切りの後の移りを落とさない）。
    - 非アクティブ化はハーネスの窓 2 つの非アクティブ化のイベントを数え、アクティブの行き来の手が自分で替えている間の分は数えない（`CanvasInputHarness.ForeignDeactivations`。前面を取りに行かないので普段は 0）。
    - 自己検査は `CanvasInputTests.ForeignDeactivation_IsNamedOnTheViolation`（同じスレッドの 3 つめの窓をアクティブにして外からの非アクティブ化を作り、前面の取得を別のプロセスの値へ差し替えて最後の手の区切りの後の前面の移りを作る。どちらも違反に名指しされ、アクティブの行き来の手は数えない）。
    - 待つ形にしない理由：テストの窓は普段から前面でないので「前面に戻るまで待つ」は成り立たず、取り返しに行くと利用者のキー入力を吸い込む。
  - テストの出力へ、Win32 から届いた入力の種類ごとの件数と実際のボタンか修飾キーが押されていた手の数と待った回数・時間と、アクティブの行き来の手の外で非アクティブになった回数を、緑の回でも書く。
  - パンの実行中に子孫の要素がキャプチャを奪う手（台帳の G6）。奪うのは WPF のコントロールの内部の処理で、流すには手の語彙をコントロールごとに広げる必要がある。G6 は台帳のきっかけ待ちのまま語彙に入れていない。
- 窓は 1 つを全部の行と種で使い回す。種の始めに図を差し替え、ズームとスクロールとミニマップを戻し、前の種の状態（進行中の状態・キャプチャ・フォーカス・選択・Undo の履歴・ズーム・スクロール）が残っていないことを表明する。
- 次元表は 3 つ。
  - Space の押下（押下から解放までを 1 ケース）：フォーカスの対象 × 来方 × 押し方（リピートの回数）を 3 因子の組まで網羅し、押下の間の最初の手と Ctrl を数える。網羅しない組は受け入れの 1 つだけ（キャンバスはタブ順に入らないので、キーボードでキャンバスへ来る経路が製品に無い）。
  - 左ボタンの押下：場所 × 押下の時のパン待機 × 押下の間の最初の手 × Ctrl（`PressCtrl`＝押下の時と解放の時の Ctrl の組。none・blip〔押下の間だけ押す〕・held・released〔押下の時だけ〕・late〔解放の時だけ〕）の 2 因子の組を全部網羅する（網羅しない組の一覧は空）。製品は Ctrl を押下の時〔`RubberBandBehavior` の追加選択・`DragBehavior` のグループ移動の抑止〕と解放の時〔`DragBehavior` のクリックの切り替え〕に読むので、2 つの時点の組を水準にする。Ctrl の押下・解放は押下の間の最初の手に数えない。
  - Space の持ち主の判定（新しい押下と、パンが持っていない押下のリピートを 1 回ずつ）：判定の時の対象 × 判定の種類 × パンの実行中かを全組網羅する（網羅しない組の一覧は空）。Space の押下の表は押下の後に重なった手しか数えないので、パンが先に始まり、その最中に Tab で移った対象で持ち主を決める順序をここで数える（夜間の種でだけ出た形）。
  - どれも数え方は仕様のモデルだけで手の列をなぞり、乱数を引かない。網羅の行（`CanvasInputRows.Coverage`・`PressCoverage`・`DecisionCoverage`）が種に依らず全組を流す。
- 失敗の記録：違反はすべて `CanvasInputHarness.Run` の 1 か所を通り、後始末（押しているものを離す・キャプチャを外す）の前に `GuiFailureDiagnostics.CaptureViolation` で窓と入力の状態と直前 30 手の状態を取って違反に持たせる。テストは既知の失敗の一覧と照合した後、`CanvasInputHarness.PublishStates` で赤にする失敗の記録だけを書く（「GUI テストの土台」）。手ごとに `GuiFailureDiagnostics.Note` で時系列へ手の区切りを書く。
- 空振りの検出：ハーネスは表明の分岐が実際に通ったことを記録し（`Exercised`）、決まった形の行の後に `CoverageGuard.ContainsAll` で必須の一覧（`CanvasInputHarness.RequiredExercises`）と照合する。表明の条件を誤って狭めると、ここが名指しして赤にする。
- 種：普段 40・夜間 400（変数 `QUICKER_CANVAS_INPUT_SEEDS`・1 種だけは `QUICKER_CANVAS_INPUT_SEED`）、1 種につき 3 つの手の列。普段の実行の所要はおよそ 14 秒。
  - Space を押さない余白・カードの押下（押下の間に Ctrl を押さないもの）は、別の乱数の列（`CanvasInputGenerator.SideSeed`）で、包める押下ごとに 90% の割合で Ctrl の held・released・late のどれかで包む。本流の乱数の引き方は変えない（包まない種の手の列は本流だけで決まる）。既定の 40 種には包める押下が数個しかないので、割合を高くして 3 つの水準を既定の種で出す（引き換えに、包める押下を包まずに流す形〔Ctrl の無いグループ移動など〕は乱数の列がまれにしか作らない。その形は網羅の行 `CanvasInputRows.PressCoverage`〔Ctrl の水準 none の行〕と決まった形の行 `group-drag-pushes-one-group-move`・`group-click-restores-members`・`external-cancel-restores-group`・`rubber-band-replaces-selection`・`blank-click-clears-selection` が流す）。
- 既知の失敗は台帳の G3（ドラッグ中の Delete で取り除いたテーブルの移動を履歴に積む）と G5（Space の押下中に外して戻すとパン待機のカーソルが戻らない）だけで、どちらも Pending（きっかけ待ち）。
- `WindowActivationTestCollection` に入れる。ハーネスは目印の API を使うがテストを持たないので、`SourceRuleTests` の規則 `window-activation-collection` の範囲の除外に理由つきで載せる。
- mutation 実証済み（Space の横取りの判定・外して戻した対象の復元・取り消しの復元・履歴の世代・ホバーのカーソル・並べ替えのドラッグ元の記録・押下の時の Ctrl の追加選択・追加選択の押下を処理済みにする・解放の時の Ctrl の読み直し・クリックの切り替え）。

## ソースを走査するガード

- ソースの規則は、規則の表（`tests/QuickER.Tests/TestSupport/Guards/`・名前空間 `QuickER.Tests.TestSupport.Guards`）の行にする。
  - 行（`SourceRule`）は、Id・守ること・照合の形・走査する範囲（`SourceScope`＝フォルダ・拡張子・明示のファイル・読む領域〔`Within`＝根からの相対パスの接頭辞。`QuickER.Provider` で本体と 5 方言のプロジェクトを 1 つの範囲にする〕・理由つきの除外）・見つける形（`GuardFinder`＝構文の節・トークン・シンボル・ファイル全体の文字列か XML）・既知の一覧（`GuardKnown`＝ファイル・何か・件数・理由）を持つ。行は領域ごとの partial（`SourceRules.{領域}.cs`）に置く。
  - 照合の形：禁止（`SourceRule.Forbid`＝一覧は理由つきの例外）と必須（`SourceRule.Require`＝一覧はあるべき出現）。どちらも「ファイル・何か」ごとの件数まで 2 方向で照合する（`GuardKnownList.AssertMatches`）。
  - 空振りの検知は 3 つ：範囲に入るファイルの最低数（`MinimumFiles`・既定 1）、同じ見つける形を別の範囲に当てた厳密な期待（`Witness`）、範囲の中の候補（規則が調べる対象）の数の下限（`Floor`＝候補を見つける形・下限・名前。同じ 1 回の走査で数える）。拾えることを別の見つける形で確かめるもの（目印が既知のテストを拾う・正本の所有者が見つかる）は、必須の規則として別の行にする。
  - 走査は `GuardScan` の 1 か所：ファイルで読む規則はすべての規則の範囲に入るファイルを 1 回ずつ読み、そのファイルに当たる規則を全部当てる（構文木はファイルごとに 1 回だけ作り、当て終えたら捨てる）。シンボルの規則は `SourceSymbolScan.SrcProjects` の各プロジェクトを `ScanNodes` で 1 回ずつたどる。
  - 自己検査の行（`SourceRuleProbe`・`SourceRuleProbes.{領域}.cs`）は、合成のソースへ規則の見つける形を当て、拾う「何か」の並びをソースの順まで照合する（拾わない書き方を拾えば並びが崩れて赤）。シンボルの規則は合成のソースを 1 プロジェクトとしてコンパイルし（条件コンパイルの変種のコンパイルも作る）、エラーが無いことも確かめる。
  - 網羅：読み方 × 照合の形 × 拾うべき出現の置き場（普通の場所・条件コンパイルの外れる分岐＝自己検査の行 `*-inactive-branch`）の組を、自己検査の行で数える（`GuardDimensions`・台帳の Guard/SourceRules）。XML は分岐を持たないので理由つきの isValid で外す。網羅しない組は 0。構文の節・トークンの必須の規則は `program-single-instance-uses`（節）と `app-ui-crash-handler-uses`（トークンの並び）で、文字列で読む必須の規則と違いコメントの中だけの表記では満たされない（自己検査の行 `*-comment-only`）。
  - ガード：`SourceRuleTests`（`Rule_Holds`＝1 行 1 規則・`Probe_Holds`・`Table_IsWellFormed`＝Id の重複・理由の空・件数・必須の規則の一覧の空・範囲の除外の理由・`SymbolScan_ResolvesBclCallsInEveryProject`・`Coverage_MatchesGaps`）。
  - 規則の表のファイル自身の文字列が tests を走査する規則に写り込むときは、範囲を狭めずに綴りを割って避ける。
- 正本の一覧と写しの一致は照合の表（`ParityRow`・`ParityRows.{領域}.cs`）の行にする。行は正本の関数・写しの関数・比べ方（Set／Multiset／Sequence／CopyWithinCanon／CanonWithinCopy。元の比べ方より弱くしない）・正本の最低数（`MinimumCanon`）を持ち、読み取りの失敗は関数が例外を投げて行の赤になる。使わない比べ方は列挙に残さない。ガード：`ParityTests`（`Parity_Holds`・比べ方の自己検査 `Comparer_DetectsDisagreement`＝比べ方 × 一致・食い違いの網羅・`Table_IsWellFormed`）。台帳は Guard/Parity。
- 英語であること（CJK が無い）は英語の文言の表（`EnglishTextRow`・`EnglishTextRows.{領域}.cs`）、プロンプトが決めた語を含む・含まない・決めた文で終わること（`PhraseRow.EndsWith`＝序数・前後の空白を除かない）は必須の文言の表（`PhraseRow`・`PhraseRows.{領域}.cs`）の行にする。英語の行は出どころの関数が返す「どこか・本文」の並びを `CjkText.Pattern` で走査し、例外を「どこか」ごとの件数まで 2 方向で照合する。UI 言語を切り替えて出力を作る行は `EnglishTextRows.UnderUiCulture` を通す（写しを置かない）。ガード：`PhraseTests`（`English_Holds`・`Phrases_Hold`・判定の自己検査 `Judge_DetectsViolation`＝種類〔英語・含む・末尾〕× 違反の有無の網羅・`Table_IsWellFormed`）。台帳は Guard/Phrases。
- src・`.github/workflows`・`scripts` のコメントがテストのクラス名を名指ししているもの（`ClaudeMdParityTests`・`DocsIndexParityTests`・`ResxKeyParityTests` など）は、表へ移してもクラスを消さない（全部のメソッドが移って空になるなら移さない）。
- ソースを走査するガードは、条件コンパイル（`#if` / `#elif` / `#else`）のどの分岐も読む。1 通りのプリプロセッサの記号でパースすると、外れる分岐（`#if !DEBUG` の中・`#if QUICKER_*` の `#else`）は無効なテキスト（トリビア）になり、そこに書いた禁止の呼び出しをどのガードも見落とす。
- 規則の表へ移していない構文のガード（UnsupportedCoverage）は、`TestSupport.ConditionalSourceParse.Parse` と `DescendantNodes` / `DescendantTokens` を通す。
  - `Parse`：ファイルの `#if` / `#elif` の条件に現れる記号を構文から集め、定義の有無のすべての組み合わせで 1 本ずつ構文木を作る。先頭は基準の設定の構文木。記号の無いファイルは 1 本だけ。
  - `DescendantNodes` / `DescendantTokens`：組み合わせをまたいで種類・範囲・トークンの並びが同じ節を 1 回だけにする（分岐の外の呼び出しを組み合わせの数だけ数えない）。範囲だけで比べないのは、分岐を含む節は範囲が同じでも子が違うため。
- シンボルの読み方（規則の表の `GuardFinder.Symbols`）：`SourceSymbolScan` が、条件コンパイルを持つファイルのあるプロジェクト（いまは QuickER.Gui だけ＝`DEBUG` と `QUICKER_*` の 3 つで 16 通り）に、そのファイルの構文木だけを差し替えた変種のコンパイル（`SourceProject.Variants`）を作る。`SourceProject.ScanNodes` が同じ規則で重ねずに返す。既知の一覧の件数は変わらない。変種のコンパイルも BCL の呼び出しを解決できることを `SourceRuleTests.SymbolScan_ResolvesBclCallsInEveryProject` が表明する。
- 記号は 1 つのファイル（変種はプロジェクト）で 6 個 = 64 通りまで。超えると黙って間引かず、ファイル名を添えて例外にする。
- テストが Roslyn のパース（`ParseText` / `ParseSyntaxTree`）を直接呼ぶのは、`SourceRuleTests` の規則 `direct-roslyn-parses` の理由つきの一覧（生成器・レンダラーの出力を 1 つの構成でコンパイル・読み取りするもの・入口そのもの・自己検査の対照とプローブ）にあるものだけ。tests/ の全 `.cs` をファイル・メソッド名と件数で厳密に照合する。
- `SourceSymbolScan` は QuickER.Gui の暗黙の using を読む（ファイル名は AssemblyName でなく .csproj の名前で付く）。
- src と tests のプロジェクトの集め方は `SourceFiles.ProjectFiles(root, area)` の 1 か所：その領域の csproj を持つフォルダごとに、フォルダの名前の csproj（`{フォルダ}/{フォルダ}.csproj`）を 1 つだけプロジェクトにする（bin / obj の下は読まない）。src は `SourceSymbolScan`（プロジェクトの組み方とプリプロセッサの記号）と照合の行 `stryker-tests-only-solution-projects`、tests は照合の行 `test-projects-run-on-mtp`（集めたうちの xunit v3 を参照するものをテストのプロジェクトにする）が通す。
  - 走査はフォルダの下の .cs を全部そのプロジェクトのソースにするので、同じフォルダのほかの csproj（WPF のビルドが途中で止まると残る一時のプロジェクト `*_wpftmp.csproj`。.gitignore 済み）をプロジェクトにすると、シンボルの規則が同じ行を 2 回数え、照合の行もビルドの残りをプロジェクトに数える（ソリューションに無いプロジェクト・中身の違う csproj なら写しの不一致として赤）。いまの QuickER.Tests は XAML を持たないので一時のプロジェクトを作らないが、規則は src と同じにそろえる。
  - csproj を持つのにフォルダの名前の csproj が無いフォルダは、どちらの領域でもフォルダを名指しして例外にする（名前の違う新しいプロジェクトを黙って読まないことにしない）。
  - ガード：
    - src：`SourceRuleTests` の自己検査の行 `raw-file-writes-build-leftover-project`（`SourceRuleProbe.ThroughProjectDiscovery`＝合成の木を一時フォルダに書き、本物の src と同じ `SourceSymbolScan.LoadSrcProjects` で組む。同じフォルダの一時のプロジェクトと obj の下の csproj を置いても、書き込みの呼び出しを 1 回だけ拾う）。集め方を元の「src の csproj を全部」に戻すと 2 回拾って赤になる。
    - tests：`ParityTests` の行 `test-project-files-skip-build-leftovers`（照合の表に置いた自己検査の行。照合の行 `test-projects-run-on-mtp` が使う関数そのものを、一時フォルダに書いた合成の木〔本物のテストのプロジェクト・隣の一時のプロジェクト・obj の下の同じ中身の csproj と xunit v3 の別のパッケージだけを参照する csproj・xunit を参照しないプロジェクト〕で確かめ、本物の 1 本だけを集める）。集め方を元の「tests の csproj を全部」に戻すと 4 本を集めて赤、bin / obj の除外を外すと obj のフォルダが名前の csproj の無いフォルダとして例外になり、src と tests の両方の行が赤になる。
    - 名前の合わないフォルダの例外は、本物の src にフォルダを置いて確かめた。
- ガード：`ConditionalSourceParseTests`（`#if !DEBUG` と `QUICKER_*` の `#else` の中の呼び出しが、1 通りのパースでは見えず全組み合わせでは見える〔構文とシンボルの両方〕・実ファイルの組み合わせの数＝UpdateFeed.cs 2・FeatureModuleCatalog.cs 8・条件コンパイルの無いファイル 1・分岐の外を重ねない・入れ子の条件・上限・QuickER.Gui の 15 の変種〔エラーなし〕）・`rule:direct-roslyn-parses`。mutation 実証済み。

## EF Core のテストの構成

- テストで DbContext のプロバイダを指定する呼び出し（`UseSqlite(` / `UseSqlServer(` / `UseNpgsql(` / `UseOracle(` / `UseMySQL(`）の直後には、必ず `.IgnoreServiceProviderCacheLimit()` を続ける。置き場は `tests/QuickER.Tests/TestSupport/EfCoreTestOptions.cs`（Integration は Compile のリンクで同じ 1 ファイルを使う）。
- 理由：EF Core は構成が違うたびに内部のサービスプロバイダを作ってプロセス全体でキャッシュし、20 を超えると ManyServiceProvidersCreatedWarning（既定でエラー）で、たまたま 21 個目を作った DbContext を失敗させる。テストはフィクスチャごと（値オブジェクトの翻訳の拡張の型が違う）・プロバイダごとに構成が違うので、全件実行で順序しだいに関係の無いテストが落ちる。製品・生成コードは変えず、テストの構成でこの警告だけを無視する。
- ガード：`SourceRuleTests` の規則 `ef-core-provider-cache-limit`（候補の数の下限 41）と `EfCoreServiceProviderLimitGuardTests`・`rule:ef-core-provider-cache-limit`。テストのソースの全呼び出しの直後にこれが続くこと（括弧の対応を読んで検査）と、内部のサービスプロバイダを 25 個作っても失敗しないこと（インスタンスごとにプロバイダが別になるシングルトンのインターセプター＝`IMaterializationInterceptor` で作る。コマンドのインターセプターでは増えない）を固定する。mutation 実証済み。

## SQLite のテストの DB

- テストが自分で作る同期・実装先の一致・翻訳パリティの SQLite の DB（同期のローカル・サーバー役、BackendParity の SQLite、`TranslatorParityAdoSqliteRuntimeTests`・`TranslatorParityEfCoreSqliteRuntimeTests`）は、接続を `SqliteLightJournal` で開く。
  - `journal_mode=MEMORY`・`synchronous=OFF`：トランザクションごとのジャーナルのファイルの作成・削除と fsync を省く。ロールバックジャーナルのままなので、ロックの意味は既定と同じ。
  - 生成された接続ファクトリを包んで外部キーの既定を保つ。EF Core は `SqliteLightJournal.EfCoreInterceptor`。
  - `SqliteTempDatabase` のスキーマ準備（`ApplyDdlAsync`・`ResetSchemaAsync`）の接続は、`SqliteTempDatabase.Create(lightJournal: true)` で作った DB だけが軽いジャーナルで開く（今は翻訳パリティの 2 つの派生だけ）。ほかの SQLite のテストのスキーマ準備は既定のジャーナルのまま。翻訳パリティは Theory の行ごとにクラスを作り直すので、行ごとに新しい DB へ DDL を当ててシードを入れ、その自動コミットの fsync が行の時間の大半を占める。
- **`PERSIST` にしない**：Windows ではジャーナルのファイルを開いたまま持ち、同じ DB を既定の接続が書き込むとコミットで消せずに `disk I/O error` になる。
- ガード：`SqliteLightJournalTests`（設定・外部キーの既定・既定の接続との混在）。翻訳パリティの行は、派生の static の関数（DB の作り方 `CreateDatabase`・QuickER 版の登録 `BuildRepositoryProvider`・`BuildValueObjectProvider`・EF Core 版の構成 `ConfigureContext`）を呼んで開いた接続を見る。mutation 実証済み。

## Oracle のコンテナの開いたカーソル

- Oracle のフィクスチャ（`tests/QuickER.Tests.Integration/OracleContainerFixture.cs`）の接続文字列（`ConnectionString`・`SystemConnectionString`）は、ODP.NET の文のキャッシュを使わない（`SelfTuning = false`。`Statement Cache Size` の既定は 0）。
  - ODP.NET の既定（`Self Tuning` が true）は、キャッシュの大きさを自動で決め、キャッシュした文 1 つにつきサーバーのカーソルを 1 つ開いたまま持つ。違う文を流したプールのセッションは、上限（`open_cursors`）の約 12 手前まで育って止まる（実測：上限 300 で 287〜288・120 で 108）。
  - そのセッションで同時に開くカーソル（DDL の再帰の SQL・PL/SQL・開いたままのリーダー）が残りを食うと ORA-01000 になる。キャッシュを満たした接続でリーダーを 8 本開いたままリセットのブロックを流すと、決まって落ちる（6 本は通る）。
  - 各テストはスキーマを作り直し、簡易 DSL の総当たり・TranslatorParity は違う文を流すので、キャッシュは消えた表の文のカーソルを持つだけ。`Statement Cache Purge=true` はプールへ戻すときにしか閉じず、同じ接続の中では溜まるので使わない。
- `ResetSchemaAsync` は、スキーマを空にする前に、ユーザー ORACLE の全セッションの `opened cursors current` の最大を SYSTEM の接続で読み、上限の半分を超えていたら、そのセッションの SID と開いている文の上位を名指しして赤にする。
  - 全セッションには、製品の接続文字列（`OracleConnectionStringFactory.Build`）で開く同期の実行器・取込のセッションも入る。製品の接続も文のキャッシュを使わない（`src/QuickER.Provider.Oracle/CLAUDE.md`「文のキャッシュを使わない」）ので、同じしきい値の下に収まる。
  - リセットは Oracle のコレクションの全テストが呼ぶので、溜めたテストの次のテストで、ORA-01000 より手前に決まって見つかる。リセットの後でなく前に見るのは、リセットそのものが ORA-01000 で落ちると名指しが出ないため。
  - しきい値の半分は、文のキャッシュを使わない接続の実測の最大（48）と、キャッシュが育ったセッション（287〜295）の間にある。読み取りは 1 回 1.4 ms 前後で、Oracle のコレクション全体の約 0.3%（600 回のリセットで合計 0.8 秒）。
- ガード：Oracle のコレクションの全テスト（リセットの読み取り）。直した後の 16 クラスの実行で、全セッションの最大は 48（599 回のリセット）。mutation 実証済み：
  - フィクスチャの文のキャッシュを戻すと、`NamedQueryDslConditionFuzzOracleRuntimeTests` の 2 単位目のリセットで赤（187/300・EF Core の SELECT を名指し）。
  - 製品の接続文字列の文のキャッシュを戻すと、`OracleSyncPlanFuzzTests` のリセットで赤（153/300・同期のスクリプトの PL/SQL とセットアップの INSERT を名指し）。

## 簡易 DSL の総当たり

- 簡易 DSL の条件の意味は、総当たりで docs の意味と照合する。`DslConditionFuzzTests`（QuickER 版 Repository・EF Core〔いずれも SQLite〕とインメモリ。MySQL の符号なし整数の図はインメモリだけ）と、Integration の `NamedQueryDslConditionFuzzSqlServerRuntimeTests`（実コンテナの QuickER 版 Repository・EF Core〔SQL Server〕・既定はシード 1 つ）と `NamedQueryDslConditionFuzz{PostgreSql,MySql,Oracle}RuntimeTests`（実コンテナの EF Core 版だけ・既定はシード 1 つ・夜間 16。`tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`「簡易 DSL の総当たりの EF Core だけの方言」）が流す。
  - 列ごとに書ける全ての形の原子（演算子・リテラルかパラメータか・否定の有無。値だけ乱数）とその NOT、乱数で組んだ合成の条件を、生成 → 実コンパイル（エラー 0・警告 0）→ NULL を含むデータで実行し、同じ実装先から読み戻した全行へオラクル `DslFuzz.Evaluate` を当てた結果と照合する。
  - 本体は `DslFuzzRunner`、実行部は `DslFuzzExecution`（QuickER.Tests の CodeGen.CSharp。Integration は TestSupport の `DslFuzz*.cs` と `CultureScope.cs` と一緒に Compile リンクする）。
  - 1 単位のコンパイルは 1 回：実行する単位（行のある単位）は、生成物に検証コード（`DslFuzzTarget.ProbeSource`）を足して `GeneratedCodeCompiler.CompileWithExtraSources` で 1 回コンパイルし、診断の検証と実行に同じ結果を使う。記録・やり直しの判定に使う診断は生成物のファイルの分だけ（XmlDoc の診断を拾うモードで、`Compile` と同じ集合）で、検証コードの警告は捨て、エラーは読み込み（`Load`）で投げる。実行するクエリの並び（名前）が最後にコンパイルしたクエリと違う（生成時に断られたクエリを外した）ときは生成し直し、ファイル名と内容がすべて同じならそのコンパイルを使い回し、違えばコンパイルし直す。診断の振り分けを外すと検証コードの CS1591 が全単位の失敗になり、生成物の警告を捨てると生成物に差し込んだ警告が記録から消える（mutation 実証済み）。
- **5 本は同じ流し方（`DslFuzzRunner.RunSuiteAsync`）で、照合は全単位が終わった後の 1 か所だけで掛ける**：
  - 網羅の段の単位がすべて終わってから種の段を始め、段の中の単位を上限つきで並べる。上限は CPU の数・最大 8（`DslFuzzRunner.DefaultParallelism`）で、`QUICKER_DSL_FUZZ_PARALLELISM` で上書きできる（1 で 1 つずつ順に流す）。1 単位は生成→コンパイル→実行の 1 本の流れで CPU を 2 本前後しか使わないので、CI の 4 vCPU では単位を 4 つ並べると CPU が埋まる。
  - 単位ごとに自分の失敗の記録を持ち、段の終わりに計画の順で全体の記録へ流し込む（`FuzzFailureLog.Absorb`）。記録（キーと例の順）と網羅の計数は、1 つずつ順に流したときと同じになる（網羅の計数はスレッドセーフで和）。書式のカルチャ（`DslFuzzRun.Culture`）はその単位の中だけで差し替える。
  - 照合の順：記録を流し込んだ単位が計画した単位とそろうこと（`CoverageGuard.ContainsAll`＝単位を流さない・記録を流し込まないと、その単位を名指しして赤）→ 網羅の宣言の誤り → 既知の失敗の一覧 → 網羅の単位のクエリをすべて照合したこと → 網羅しない組。
  - 単位どうしで 1 つのスキーマを作り直す実装先（EF Core だけの 3 方言）は `DslFuzzBackend.Exclusive` を持ち、開いてから閉じるまでをほかの単位と重ねない（生成・コンパイルは重ねる）。単位・実装先ごとに別のデータベース・ファイルを使う実装先（SQL Server・SQLite・インメモリ）は持たない。
  - SQL Server の派生は自分のコレクション（`SqlServerDslFuzzContainerCollection`＝ほかの SQL Server のテストと別の SQL Server のコンテナ）で流す。`SqlServerContainerCollection` に置くと、夜間の種の数の総当たりがほかの SQL Server のテストの後ろに直列で並び、Integration の夜間のジョブの終わりの時刻を決める。このコレクションには、夜間に流れない実 SQL Server の小さい塊の決定的なシナリオ（`SyncSupportAdoSqlServerSmallChunkRuntimeTests`）も置く（普段の CI の ubuntu のジョブでこのコレクションに空きがあるため。理由と実測はコレクションの remarks）。単位・実装先ごとのデータベースの接続はプールし（プールのキーはデータベースごと）、データベースを捨てる前に `SqlConnection.ClearPool` で空にする。プールしないとクエリごとに TCP を張り直し、単位を並べると TIME_WAIT がエフェメラルポートを使い切る（Windows の Docker Desktop で最大 14,976／16,384 を実測、プールで 81）。
  - mutation 実証済み（段の単位を 1 つ流さない・1 つの単位の記録を流し込まない・網羅の単位の観測を捨てる、の各回で赤。段の順を入れ替えても結果は変わらない＝記録は段ごとに計画の順で流し込むので、網羅の段を先に流すのは結果に出ない取り決め）。
- **オラクルは docs の写しで、実装の挙動を写さない**：「クエリ（式木 → SQL 変換）」節の NULL の規則（NOT と `<>` は C# の否定と同じ・文字列一致は NULL の行がどちら向きでも一致しない・IN の箇条＝null を含むリストは NULL の行に一致し、null だけのリストは NULL の行だけ、空のリストは IN が偽で NOT IN が真）と、「大文字小文字・空白・日付部品」の表（`DslCaseRule`）。条件の読み方（優先順位）は「簡易 DSL と名前付きクエリの制約」節の写しで、描画だけが使う（構文木は生成器が作る）。
  - 大文字小文字の扱い：インメモリは序数、SQLite の QuickER 版 Repository は ASCII の英字だけを畳む、EF Core（SQLite）は格納先次第、SQL Server は照合順序。
  - EF Core だけの方言（docs の表の方言の行）：
    - PostgreSQL は序数で、固定長の列の `=`・`<>`・IN・ワイルドカードの無い LIKE は読み戻した詰めた値の末尾の空白を外して比べる（比べる値の末尾の空白の扱いで変わる行は判定しない）。
    - MySQL は大文字小文字・アクセント・合成済みの文字と分解形・`ß` と `ss` を畳むと結果が変わる行を、`=`・IN を含めて判定しない（StartsWith・EndsWith はパターンの末尾の空白を外すと変わる行も）。
    - Oracle は序数で、空文字列との `=`・`<>` と、空文字列を含む IN・NOT IN のリストは、NULL でない行のどれにも（否定でも）一致しない。この規則は、簡易 DSL の文字列のリテラルが変数（パラメータ）として生成されることが前提（手書きの LINQ のリテラルの `""` は docs の事実として書くだけ）。
  - 大文字小文字か末尾の空白だけで結果が変わる行は判定しない。NULL の行と、照合順序に依らず決まる行は判定する。
- 型の検査が断ると決まっているリテラル（ulong を超える値・素の ulong の列に負の値・符号付きの列に long を超える値・値オブジェクトの内包型の範囲外）は、「警告で飛ばされること」を表明する。
- EF Core（SQLite）の decimal の順序比較だけは、プロバイダの制限として `ExcludedOnEfCoreSqlite` の 1 か所で流さない。
- 結果は既知の失敗の一覧 `DslFuzzKnownFailures` と厳密に照合する（一覧に無い失敗も、載っているのに起きない失敗も赤）。一覧は空で保つ。直せない失敗を受け入れるときだけ足す。名前の総当たりの一覧 `NameFuzzKnownFailures` も空。
- キーがシードで揺れないよう、原子の形は列ごとに全て作り、範囲外のリテラルは合成の条件へ混ぜない。
- IN のリストの形（`DslIn.ListShapes`）：値の並ぶリスト・空・値と null・null だけの 4 つを、原子の形（次元表の因子 Shape の `in`・`in-empty`・`in-with-null`・`in-all-null`）として列ごとに作り、合成の条件では乱数で選ぶ。null を入れるのは要素が参照型のリストだけ（値オブジェクトなしの文字列の列と、値オブジェクトありで列で型付けしたリスト）。型トークンで型付けして値オブジェクトへ持ち上げるリストは `Create(null)` が検証エラーになる（docs の値オブジェクトの節）ので入れず、値型のリストは null を持てない。
- 括弧の書き方（`DslGrouping`）：構文木は同じまま、Explicit（原子以外を必ず括弧で包む）と Minimal（docs の優先順位で決まる括弧を省く＝括弧を残すのは NOT の対象の AND / OR と AND の項目の OR だけ）で描画する。合成のクエリは種の乱数で選び、網羅の単位は描画の変わる合成のクエリを Minimal でもう 1 本ずつ流す（名前の末尾 `g`）。次元表の因子 Grouping（none・parenthesized・precedence）は、原子の祖先に優先順位が括弧の代わりをし得る組（`DslFuzz.IsPrecedenceEdge`＝OR の項目の AND・AND / OR の項目の NOT）があるかと、その組をどちらで書いたかを数える（原子だけのクエリは none だけ＝`isValid`）。
- 文字列のリテラルの `'`（docs：`''` と 2 つ重ねて書く）：値のプール（String・FixedString・GuidKey）に `'` を含む値を持ち、描画は `DslFuzz.QuoteText`、LIKE の形とオラクルの値は `DslFuzz.Unquote` で読む。次元表の因子 Quote（none・plain・escaped＝`DslFuzz.QuoteOf`）。種の単位は値のプールから乱数で選び、網羅の単位は文字列のリテラルの原子を両方の値で作る（`AllAtoms` の `bothQuotes`）。`isValid` は形と列の種類で決まる組（パラメータ・IN・NULL 判定・小数のリテラル・順序比較は文字列のリテラルを持たず、LIKE と文字列一致のリテラルは必ず持ち、文字列の列でない原子は持たない）だけ。
- キーワードと不等号の綴り（`DslSpelling`＝大文字と `<>`・小文字と `!=`・先頭だけ大文字と `<>`。docs：キーワードは大文字小文字を区別せず `!=` は `<>` と同じ）：構文木は同じで描画だけが変わる。原子のクエリと網羅の単位の合成のクエリは番号で回し、種の合成のクエリは乱数で選ぶ。次元表の因子 Spelling。
- 整数の列と小数のリテラル（docs：素の整数の列は数として比べ、整数の値オブジェクトの列は断る）：形 `compare-{eq,lt,ge}-literal-fractional`（`DslFuzzDimensions.FractionalOps`＝x.5 の値と整数で結果の違う 3 つ）。値は 2 進で正確な x.5 の値だけ（オラクルの decimal の比較と C# の double の比較が食い違わない）。値オブジェクトありの単位は等値の 1 つを断られる原子としてだけ作る（`RejectedByTypeCheck`）。
- 黙って空振りしないよう、実装先・単位ごとに照合したクエリが 100 未満なら赤（`DslFuzzRunner.MinimumCheckedQueries`）。
- 単体の総当たり（`DslConditionFuzzTests`）の種の段は、族・TimeSpan・DateTimeOffset の種の単位（`DslFuzzUnit.ThinnedAtNightly`＝SQLite の 6 つ・MySQL の 4 つ）を普段の種（1・2）と偶数の種でだけ流す（`DslFuzzUnits.RunsAtSeed` の 1 か所。夜間 80 種のうち 41 種）。主の単位（plain・vo・vo-guidkey）と浮動小数点の単位はどの種でも流す。
  - 理由：夜間のジョブの時間の予算（unit-nightly は 50 分未満を目安にする）。族の単位は列の種類を 1 つの族に絞るので組の空間が狭く、主の単位と一番新しい族の浮動小数点の単位は幅を残す。
  - 単位は作ってから選ぶので、種ごとの乱数の引き方と種の指紋は変わらない（`EngineFingerprintDriftTests`）。普段の種は必ず流すので、夜間に新しい網羅の欠けは出ない（網羅しない組の一覧は普段の既定の種の数で書く）。
  - Integration の 4 本の総当たりは間引かない。
  - ガード：`DslConditionFuzzTests.NightlyThinningRows_MatchExpectation`（種ごとの期待の行。偶数の判定・普段の種・単位の印のどれを外しても赤＝mutation 実証済み）・`Dsl/SqliteMySql`・`Dsl/SqlServer`・`Dsl/PostgreSql`・`Dsl/MySql`・`Dsl/Oracle`。
- 網羅の単位：`DslFuzzUnits.Coverage(方言)`（SQLite・SQL Server・MySQL に 1 つずつ・種に依らない＝種の指紋の要約の外。名前は `coverage-{方言}`）を、両テストが種の前に流す（単独の種では流さない）。
  - 単位は主キーを GuidKey にし（値オブジェクトあり）、主キーを参照する NULL 許容の自己参照の外部キー列 `parent` を持つ（`DslFuzzUnit.SelfReference`＝BuildDiagram が自己参照のリレーションを足し、外部キーの値オブジェクトの統一で GuidKey になる。行の parent はその行より前の行のキーか NULL）。
  - 列は種の単位と同じ。MySQL は種の単位に無い固定長の文字列・符号つき整数・decimal・日時・Guid（`char(36)`）も持つ。MySQL の主キーと `parent` は `varchar(36)`（固定長の `char(36)` は型マッパーが Guid へ写すので、string の主キーの GuidKey にならない）。
  - クエリは `DslFuzzGenerator.CoverageQueries`（乱数はこの中だけで引き、`Queries` の引き方に触れない）。網羅の単位で初めて現れる列の種類の列の原子のクエリと、戻り形 4 つと射影の非 NULL 指定のそれぞれで、原子の形・自身の否定・列の種類のまだ出ていない水準を足す原子を貪欲に選んで 6 つずつ OR でまとめ、1 つおきに NOT で包んだ合成のクエリ。型の検査が断る原子と EF Core（SQLite）が流さない decimal の順序比較は使わない。射影の非 NULL 指定は、射影する列の IS NOT NULL と AND でつなぐ。
  - 単位のクエリは、型の検査が断ると決まっている原子のものを除き、構成のどの実装先でも照合したクエリにならなければ、`DslFuzzCoverage.UncheckedProblems` が単位・範囲・クエリを名指しして赤にする。そのため網羅の単位には `MinimumCheckedQueries` を掛けない（`DslFuzzRunner.RunAsync` の `minimumChecked`）。
  - NOT の入れ子：次元表の因子 NotNesting（none・single・double・triple・group-and・group-or＝原子の直上の NOT の連鎖の段数か、直上に NOT が無ければ最も近い NOT が包む AND / OR）を `DslFuzzDimensions.Observe` が構文木から数える。`isValid` は「NOT が無ければ NOT の数は偶数」「原子だけのクエリ（原子 1 つかその NOT 1 つ）は 2 段以上・合成を包む NOT を持たない」の 2 つだけ。網羅の単位は、形・否定・列の種類の全水準を足す原子を 6 水準ごとにその形で包んだ一覧のクエリ（1 つおきに外側をもう 1 つの NOT で包む）と、一覧以外の戻り形・射影の非 NULL 指定ごとに 6 水準を 1 つずつ持つクエリで、種に依らず全組を埋める。
  - 決まった形のクエリ（`DslFuzzGenerator.FixedQueries`）：NOT NOT 原子・NOT NOT NOT 原子・NOT (AND (比較, IS NULL))・NOT (LIKE OR 比較)・肯定の LIKE と同じ LIKE と IS NULL の OR の NOT・前置 NOT と NOT LIKE の重ね・整数の列の範囲の両端のリテラル。値オブジェクトなしの経路は SQLite の `DslFuzzUnits.PlainCoverage(sqlite)` が流す。
  - 値オブジェクトなしの網羅の単位 `DslFuzzUnits.PlainCoverage(方言)`（SQLite・SQL Server・MySQL に 1 つずつ・名前は `coverage-{方言}-plain`）：種の単位と同じ列（MySQL は網羅の単位と同じく固定長の文字列・符号つき整数・decimal・日時・Guid も持ち、その列の原子のクエリを作る）で `CoverageQueries` を流す。値オブジェクトなしでだけ書ける形（整数の列と小数のリテラル＝値オブジェクトの列は型の検査が断る）の組を種に依らず埋める。SQLite の単位だけ決まった形のクエリも流す。
  - 特殊な文字列とカルチャ：SQLite の 2 単位（`Coverage`・`PlainCoverage`）だけ、列 `s` に合成済みの「が」・分解形の「か＋濁点」・ソフトハイフンを無視すると a で始まる値を入れ、前方・後方・部分一致とソフトハイフンの LIKE を足す（SQL Server は照合順序で合成済みと分解形が等しくなるので足さない）。網羅の単位は書式のカルチャをインバリアントにして流し、SQLite の 2 単位の序数のクエリ（`DslFuzzGenerator.OrdinalQueryPrefix`＝KO0〜KO3）だけをインメモリの範囲で ja-JP・tr-TR でも流し直す（インメモリは序数＝オラクルは `DslCaseRule.Ordinal` のまま。カルチャで結果が変わり得るのはインメモリの文字列一致の比べ方だけなので、ほかのクエリは周回しない）。
  - 網羅しない組の一覧は、受け入れ（方言が列の型として持てない種類・EF Core の SQLite プロバイダの decimal の順序比較）だけ。
- 条件を外す印（`QueryParameter.OmitWhen`。docs：一番外側の AND の項のうち、印のあるパラメータが null〔「空」の印なら null か空文字列〕のものを外す・空のリストは外さない）の水準：
  - 種の単位は、作り終えたクエリの一番外側の AND の項（AND の入れ子は平らにする）にだけ出てくるパラメータに、別の乱数の列（`DslFuzzGenerator.OmissionSeed`）で印を付け、引数を null・空文字列・空のリスト・元の値へ付け直す（`WithOmissions`）。本流の乱数の引き方は変えない（種の指紋は印の付け方の分だけ変わる）。
  - 網羅の単位（`Coverage`・`PlainCoverage`）は、乱数を引かずに印 × 引数の形 × 原子の種類の意味のある組を、単独の項と印の無い項と並べた形で作る（`OmissionCoverageQueries`＝`KQ{i}`。全部の項が外れる形・同じパラメータの 2 つの項・AND の入れ子も）。
  - 数えるのは別の次元表 `DslFuzzOmission.Table`（印 × 引数の形 × 原子の種類の 3 因子の組・値オブジェクトの有無・クエリの形。網羅しない組の一覧は空）。主の次元表に因子を足さないのは、主の表の 2 因子の組が全部の因子にかかり、印の無いクエリの数え方が変わるため。
  - オラクルは docs の文を写し、生成の `if` の並びは写さない。項が OR 群なら外れない選択肢の OR で判定する（判定は `DslFuzz.RemainingTerm` の 1 か所で、網羅の計数の全部外れたかの判定も同じ関数を通す）。作らない形（NOT の下の印・規則に合わない OR 群・リストと文字列でない値への「空」の印）は `DslFuzzNotGenerated` の宣言 omission-outside-top-level-and・empty-omission-on-list-or-non-string（受け持つ守りは生成の診断の行とツールの行）。
  - OR 群：種の単位は OR の中のパラメータに印を付けない（宣言 omission-or-group-in-seed-units）。網羅の単位の決まった形（`DslFuzzGenerator.OmissionOrGroups`＝選択肢ごとに違うパラメータの群と全部同じパラメータの群・選択肢の形は原子・AND・NOT・全部残る・一部が残る・全部外れる）を作り、別の次元表 `DslFuzzOmission.OrGroupTable`（選択肢の残り方 × 形 × パラメータ × 外れたか × 値オブジェクトの有無の 2 因子の組。網羅しない組の一覧は空）を網羅の単位で必須にする。
  - mutation 実証済み（オラクルの外す規則を外す・「空」を null だけにする・空のリストも外す、の各回で赤）。
  - 値のプールの端の網羅の単位 `DslFuzzPoolEdges.Coverage(方言)`（5 方言に 1 つずつ・種に依らない・名前は `coverage-{方言}-pool-edges`・値オブジェクトなし。種の単位と既存の網羅の単位の列の引き方・種の指紋を変えないため別の単位にした）：日時の列と Kind 違い（Utc・Local）・行の日の翌日の 1 tick 前の比較と IN、整数の列と列の型の範囲の外の int64（型トークン）の比較（NULL を許す列の IN は要素型が合わず型の検査が断る＝警告で飛ばされることを表明、NOT NULL の列は IN も流す）、文字列の列と末尾が全角の空白・タブの値と全角の英数字（`TextEdges.FullwidthCapitalA`・`FullwidthDigitOne`）の比較・LIKE・文字列一致・IN（SQL Server と MySQL の既定の照合順序は全角と半角を区別せず、全角の空白を半角の空白と同じに扱うので、オラクルの `Collation`・`MySql` は全角を半角へ畳む `FoldWidth` で畳むと結果が変わる行を判定しない＝docs の「大文字小文字・空白・日付部品」の表と MySQL・SQL Server の等値の段落の写し。畳みを外すと実 DB の SQL Server・MySQL で赤になることを 2026-11-27 に確かめた）、固定長のバイナリの列（SQL Server・SQLite・MySQL の `binary(4)` と Oracle の `RAW(4)`）と長さちょうどの値。値は `DateTimePool`・`IntegerPool`・`TextEdges` から引く（`TextEdges.IdeographicSpace`・`Tab` を足した）。100 ナノ秒の桁まで持つ列（SQLite・SQL Server）だけ 1 tick 前を行にも置き、マイクロ秒の列（PostgreSQL・MySQL の `datetime(6)`・Oracle）は比べる値だけにする（docs の端数を落とす割り切り）。DSL に `_` のワイルドカードは無いので使わない。SQLite の QuickER 版は値を `AddWithValue` に任せるので、Kind・端数を読む製品の腕は SQL Server・PostgreSQL にあり、SQLite・インメモリでは `EscapeLike` と整数の列の変換（`ChangesColumnValue`）の mutation で赤になることを確かめた。
- 列の型の族（bool・バイナリ）は、既存の単位の列に足さず族の単位で流す（既存の単位の乱数の引き方と、種の指紋の要約の既存の行を変えないため）。
  - 種の単位は各方言の種の単位の列挙の末尾の `{方言}-families`・`{方言}-families-vo`、網羅の単位は `DslFuzzUnits.FamiliesCoverage`（`coverage-{方言}-families`・`-families-plain`）。列は bool（NULL 許容と NOT NULL）・可変長のバイナリ（NULL 許容と NOT NULL）・固定長のバイナリ（固定長を持たない PostgreSQL・Oracle は可変長）・相方の整数。
  - 形はパラメータとの `=`・`<>`・IN・NULL 判定だけ（DSL に真偽値・バイナリのリテラルが無く、順序比較は型の検査が断る＝`isValid`）。
  - バイナリの値のプールは末尾の 0x00 だけが違う組を持つ。オラクルは実装先ごとの `DslFuzzBackend.BinaryRule` で比べる（SQL Server の QuickER 版は固定長の列と比べる値をその列へ保存したときの値に直してから比べ、SQL Server の EF Core 版は両側の末尾の 0x00 を外して比べる＝docs の「大文字小文字・空白・日付部品」の節のバイナリの段落とその既知の割り切り）。固定長の列の比べる値のプール（`DslColumn.OperandValues`）は、列の長さを超える値（超えた分が 0x00 だけの値とそうでない値）も持つ（行には書かない）。Oracle の空のバイナリは空文字列と同じ規則（`DslCaseRule.Oracle`）で、Oracle の NOT NULL のバイナリの列の値のプールは空の配列を持たない。
  - 並び替えの列は bool も使い（false が先でどの DB も同じ）、バイナリは使わない（作らない形の宣言）。
- TimeSpan の列も既存の単位の列に足さず、各方言（SQLite・SQL Server・PostgreSQL・MySQL）の種の単位の列挙の末尾の `{方言}-timespan`・`{方言}-timespan-vo` と、網羅の単位 `DslFuzzUnits.TimeSpanCoverage`（`coverage-{方言}-timespan`・`-timespan-plain`）で流す。Oracle は TimeSpan へ写す型を持たないので作らない（作らない形の宣言）。
  - 形はパラメータとの比較（順序比較を含む）・IN・NULL 判定（DSL に TimeSpan のリテラルは無い＝`isValid`）。並び替えの列にも使う。
  - 値のプールは docs の TimeSpan の既知の割り切りの写し：SQLite・SQL Server は日の中（0〜24 時間未満・100 ナノ秒の端数も）、PostgreSQL の `time` の列は日の中（比べる値は範囲の外の値〔`DslFuzz.OutOfDayPool`〕も持つ。time は 0〜24:00:00 しか持たず、EF Core 版は範囲の外の値の書き込みを断る）、PostgreSQL の `interval` の列は負の値・1 日超の値と比べる値に範囲の外の値、MySQL は ±838:59:59 の中の負の値・1 日超の値。PostgreSQL・MySQL の値はマイクロ秒の粒度。
  - 列の型の範囲（`DslColumn.TimeRange`）の外の値は次元表の因子 ValueFit の beyond-range に数える。範囲の外の値と比べる形は、SQL Server の QuickER 版だけで流す網羅の単位 `DslFuzzUnits.SqlServerOutOfDayCoverage`（`coverage-sqlserver-timespan-out-of-day`・原子 `KT*` と合成 `KX*`）と、PostgreSQL の `time` の列（比べる値のプール）が作る（SQL Server の EF Core 版は範囲の外の値を送れず例外にする）。
  - EF Core（SQLite）は TimeSpan の列の順序比較と並び替えを流さない（`ExcludedOnEfCoreSqlite`）。SQLite の網羅の単位は、それを作らない単位（生成器の `UnorderedClrs` に TimeSpan を入れる）を 3 実装先で、作る単位 `coverage-sqlite-timespan-ordered{,-plain}` を QuickER 版とインメモリで流す。
  - オラクルは C# の TimeSpan の比較（`CompareValues`）だけで、方言ごとの割り切りは値のプールで表す。
- DateTimeOffset の列も既存の単位の列に足さず、SQLite・SQL Server・PostgreSQL・Oracle の種の単位の列挙の末尾の `{方言}-datetimeoffset`・`{方言}-datetimeoffset-vo` と、網羅の単位 `DslFuzzUnits.DateTimeOffsetCoverage`（`coverage-{方言}-datetimeoffset`・`-datetimeoffset-plain`）で流す。MySQL は DateTimeOffset へ写す型を持たず、PostgreSQL の timetz は瞬間で比べないので作らない（作らない形の宣言）。
  - 形は TimeSpan と同じ（パラメータとの比較・順序比較・IN・NULL 判定・並び替え）。オラクルは C# の DateTimeOffset の比較（瞬間）だけで、方言ごとの割り切りは値のプールで表す：SQL Server・Oracle は時差の混ざった値（同じ瞬間の別の時差・局所の時刻の順と瞬間の順が逆の組・端。SQL Server は 100 ナノ秒の端数も）、SQLite は時差をそろえた値（TEXT で持ち、同じ時差の値どうしでだけ瞬間の順と一致する）、PostgreSQL は時差 0 の値（timestamptz は Npgsql が時差 0 でない値を断る）。
  - SQL Server の NULL 許容の列は `datetimeoffset(2)` で、比べる値に列の桁より細かい値を持つ（`DslColumn.FractionalScale`＝次元表の因子 ValueFit の beyond-scale）。
  - EF Core（SQLite）は順序比較と並び替えを流さない（`ExcludedOnEfCoreSqlite`）。SQLite の網羅の単位は TimeSpan と同じく、作らない単位を 3 実装先で、作る単位 `coverage-sqlite-datetimeoffset-ordered{,-plain}` を QuickER 版とインメモリで流す。
  - DateTime と DateTimeOffset の混在（型の検査が断る）：単位は NOT NULL の DateTime の列 `dt` を相方に持ち、DateTimeOffset の列と `dt` に `DslColumn.ProbesDateTimeMix` を立てる。生成器はその列にだけ、もう一方の型の型トークンのパラメータとの等値・順序比較と、値の並ぶリストの IN を、断られる原子のクエリとして作る（形 `compare-*-param-rejected`・`in-rejected`。警告で飛ばされることを表明する）。
- 浮動小数点（float・double）の列も既存の単位の列に足さず、5 方言の種の単位の列挙の末尾の `{方言}-floating`（値オブジェクトなしの 1 本だけ。夜間の時間のため）と、網羅の単位 `DslFuzzUnits.FloatingCoverage`（`coverage-{方言}-floating`・`-floating-plain`）で流す。
  - 列は float（SQLite は無い＝作らない形の宣言）・double・相方の整数（NULL 許容の int・bigint と NOT NULL の bigint）。Oracle は `BINARY_FLOAT`・`BINARY_DOUBLE` だけ（NUMBER 系の `FLOAT` は作らない形の宣言）。
  - 形は数値のリテラル・パラメータとの比較（順序比較を含む）・IN・NULL 判定・並び替え。リテラルは綴りのプール（`DslColumn.LiteralValues`＝指数表記を持たない 10 進の綴り）から取り、オラクルの値は綴りを列の型で読む（C# のコンパイラと同じ丸め）。
  - オラクルは C# の 2 項の数値の昇格の写し（`CompareFloating`＝どちらかが double なら double、そうでなければ float へ変換して比べる。-0.0 と 0.0 は等しい）。NaN・無限大は値のプールに入れない（docs の既知の割り切り・作らない形の宣言）。MySQL の割り切り（float の列の 6 桁の読み戻しと等値・整数 × 浮動小数点を丸めずに比べる）は値のプールで表す（float の列は 2 進で正確で 6 桁以内の値、相方の整数の列は 2^24 の内側）。
  - float の列と float に入らない double の値（型トークン float64）の比較は次元表の因子 ValueFit の水準 beyond-precision に数える。
  - 整数 × 浮動小数点の原子（`DslFuzzGenerator.IntegerFloating.cs`・別の乱数の列 `IntegerFloatingSeed`・パラメータ名の接頭辞 `z`）：NULL 許容の int・bigint の列と float32・float64 の型トークンのパラメータの比較、NOT NULL の bigint の列 IN / NOT IN の double のリスト。値は丸めると行に重なるもの（16777216f・2^53）と、decimal へ正確に変換できる丸めの値（1e8f・1e16＝SQL Server の QuickER 版が整数の列の型で束縛しうる値）。網羅の単位は 3〜6 行目に丸まる値の行（16777217・2^53+1・100000001・10000000000000001）を必ず入れる。SQLite は float32 を作らない（float32 も double）。網羅の単位だけ、鏡の形（float の列と int32 の型トークンのパラメータ 16777217・double の列と int64 の型トークンのパラメータ 2^53+1）も作り、3 行目の浮動小数点の列に丸めた先（16777216f・2^53）を入れる（種の単位は作らない＝種の指紋を変えない。値の側の変換を外して束縛する形は、夜間の種のパラメータの使い回しでだけ出ていた）。
  - オラクルの昇格（float どうしは float）を「いつも double」に壊しても QuickER.Tests は緑のまま：SQLite に単精度の型が無く、MySQL は 2^24 の内側に絞るので、float と double で答えの違う値が QuickER.Tests の単位に無い。この規則の守りは Integration の SQL Server・PostgreSQL・Oracle の総当たり（SQL Server で 18 件が赤になることを確かめた）。
  - 手書きの LINQ の述語の表（`TranslatorParityPredicateRows`）には浮動小数点の行を足していない：直した翻訳器の経路（SQL Server の `QueryValueFits`・SQLite の `AsFloatingColumn` の比較と IN）は総当たりが通り、値が左・否定の反転は既存の型の行が同じ経路を守っている。足すと述語の表のフィクスチャに浮動小数点の列を足して再生成になる。
- パラメータの使い回し（次元表の因子 ParameterReuse・原子ごと）：同じパラメータを同じ列の原子どうし・同じ種類のほかの列・より広い種類のほかの列（int と bigint・decimal など）で使う形と、IN のリストを同じ列の IN と NOT IN・ほかの列の IN で使う形。型の検査が受け付ける組だけを作る（値オブジェクトの列どうしは型トークンで型付けしたパラメータか、値オブジェクトの型を共有する GuidKey の主キーと自己参照の外部キー）。水準は参照するパラメータ名・相手の列・パラメータの型とこの原子の列の種類から数える（`DslFuzzDimensions.ReuseOf`。同じ原子のインスタンスを 1 つのクエリに 2 回置かない）。
- 並び替え（次元表の因子 Ordering・クエリごと）：並べない・主キーだけ・列 1 つの後に主キー・列 2 つの後に主キー。主キーより前の列は整数・decimal・日時に限り、最後に必ず主キーを置く（同点を作らない）。文字列の列では並べない（作らない形の宣言）。一覧も並べられる（`DslQuery.ListOrdered`）。EF Core（SQLite）は decimal の列での並び替えも `ExcludedOnEfCoreSqlite` で流さない。
  - 照合は「追加の列 → 主キー」の並びで期待を決める。単一は並びで最初に真になる行、射影と並べる一覧は返した行を同じ並びで並べ直した順との一致。NULL の位置は実装先ごとの宣言 `DslFuzzBackend.NullOrder`（docs のインメモリの節「実 DB との既知の乖離」の写し。PostgreSQL・Oracle の EF Core 版は昇順で末尾、ほかの実装先は昇順で先頭）。
  - 件数と原子だけのクエリは並べない（原子だけのクエリは並べない一覧と定義する）、単一・射影はいつも並べる＝`isValid`。
- 種の単位の追加のクエリ：パラメータを使い回す `S{i}` と列で並べ替える `O{i}` を 6 本ずつ、本流と別の乱数の列（`DslFuzzGenerator.SideSeed`・パラメータ名の接頭辞 `q`）の生成器で作って末尾に足す（本流の列・行・クエリの引き方を変えない）。
- 網羅の単位の決まった形（`DslFuzzGenerator.ReuseAndOrderingCoverageQueries`）：次元表の網羅すべき組のうち、ParameterReuse・Ordering とほかの因子の組で、網羅の単位のほかのクエリがまだ持たない組を足すクエリを貪欲に選ぶ（名前は `KR{i}`・`KB{i}`）。1 段目は使い回しの組を NOT の入れ子の 6 水準 × 戻り形 5 つ × 括弧の書き方 2 つで包んだ候補、2 段目はほかのクエリの並びの水準を変えた写しの候補。網羅すべき組は次元表から引くので、因子・水準を足すと選ぶクエリも増える。
  - 網羅の単位は、同じ種類の列がほかに無いフィルタの列ごとに相方の列（`{列}_r`）を持つ（どの種類の列でも、ほかの同じ種類の列で使い回す形を作るため）。相方の値は乱数を引かずに元の列の 7 行先を写す。
- 列の型に入らない値（次元表の因子 ValueFit＝none・fits・beyond-scale・beyond-range・beyond-charset。判定は `DslFuzzDimensions.ValueFitOf`）：decimal の列とスケール・整数部の外の値（列で型付けしたパラメータ・広い型トークン `decimal(18,6)`・`int64` のパラメータ・リテラル・IN）、NULL を許す byte・short・int の列と decimal の型トークンの小数・範囲の外の値、整数の列と範囲の外の小数のリテラル、Unicode でない列（`DslColumn.NonUnicode`＝SQL Server の varchar・char の単位 `sqlserver-ansi`）と ASCII の外の文字を含む値（値のプールは末尾の空白で終わる値も持ち、オラクルは Unicode でない列の文字列一致で列の値の末尾の空白を数えない＝docs の表の SQL Server の行・`DslFuzz.MatchValue`）。値は列の型へ丸めたり `?` に化けたりすると行の値に重なるものを選ぶ（SQL Server の EF Core 版が値を列の型で束縛すると赤になる）。
  - 種の単位は 3 本目の乱数の列（`DslFuzzGenerator.OutOfTypeSeed`・パラメータ名の接頭辞 `r`）の生成器で、絞った形の原子のクエリ `X{i}` を末尾に足す（本流・使い回しと並び替えの列の引き方を変えない）。網羅の単位は、値オブジェクトなしの単位（`DslFuzzUnits.PlainCoverage`）と SQL Server の Unicode でない列の単位 `DslFuzzUnits.SqlServerAnsiCoverage`（`coverage-sqlserver-ansi`）が全ての形の合成のクエリ `KX*` を持つ（SQLite の単位は EF Core〔SQLite〕が流さない decimal の列の順序比較を作らない）。
  - bigint の列と decimal のパラメータ：NULL を許す bigint の列と、decimal の型トークン（`decimal(18,6)`・`decimal(38,6)`・`decimal(18,2)`）のパラメータの比較を、4 本目の乱数の列（`DslFuzzGenerator.BigintDecimalSeed`・パラメータ名の接頭辞 `w`）の生成器で作る。種の単位は絞った形の原子のクエリ `Y{i}` を末尾に足し、値オブジェクトなしの網羅の単位（`DslFuzzUnits.PlainCoverage`）は 6 つの演算子の原子のクエリ `KY{i}` を持つ。行の値のプールは long の上限と下限を持つので、SQL Server の EF Core 版が列を CAST する decimal の型の整数部の桁をいつも試す（生成の DbContext が既定の decimal の型を広げないと、どの値でも桁あふれの例外になる）。比べる値のプールに整数の値（0・1・-1・10）を持つので、SQLite の EF Core 版が整数と decimal の等値を文字列で比べる形も試す（実行器の書き換えを外すと赤）。byte・short・int の列の原子（3 本目の列）の引き方は変えない。
  - SQL Server の money・smallmoney：網羅の単位 `DslFuzzUnits.SqlServerMoneyCoverage`（`coverage-sqlserver-money`）が、列の型に入らない値の原子 1 つずつのクエリ `KM*`（経路ごとの結果を読む）と合成のクエリ `KX*` を持つ。列の型に入るかは列の `Money`（`DslMoneyType`＝小数 4 桁と型の端。範囲は 10 の累乗の桁で表せない）で決め、値のプールは money 用（小数 5 桁で 4 桁へ丸めると行の値に重なる値・型の範囲の外の値）。種の単位は money の列を持たない（種の生成器の入力と指紋を変えない）。PostgreSQL の money の列は `Money` を立てない（比べる値は money で送られて丸められる docs の既知の割り切り）。
  - SQL Server の datetime・smalldatetime：網羅の単位 `DslFuzzUnits.SqlServerLegacyDateTimeCoverage`（`coverage-sqlserver-legacy-datetime`）が、列が読み戻せない値の原子 1 つずつのクエリ `KL*` と合成のクエリ `KX*` を持ち、QuickER 版と EF Core 版で流す。列の `LegacyDateTime`（`DslLegacyDateTimeType`＝datetime は範囲の中でミリ秒の 1 の位が 0・3・7、smalldatetime は範囲の中の分ちょうど）が入るかを決め、因子 ValueFit は範囲の外を beyond-range・刻みの外を beyond-scale に数える。行の値は読み戻せる値だけ（オラクルは C# の比較のまま）で、比べる値のプールは刻みの外・窓（.0031・.0068＝読み戻す値と 1/300 秒の刻みの間）・範囲の外と、smalldatetime の秒（29.998・29.999・30 秒ほか）。種の単位は datetime・smalldatetime の列を持たない（指紋を変えない）。DateTime × beyond-scale・beyond-range を全範囲の組にしたので、SQLite・インメモリ・PostgreSQL の受け入れと、MySQL・Oracle の EF Core 版のきっかけ待ち（`DslFuzzDimensions.LegacyDateTimeGaps`）を網羅しない組に持つ。
  - 作らない形（作らない形の宣言）：値オブジェクトの単位（`Create` が型の外の値を断る）。
  - 網羅しない組：SQLite・MySQL の範囲の beyond-charset（受け入れ）・使い回しと列の型の外の値（Pending）・EF Core（SQLite）の decimal の値の順序比較のリテラル（受け入れ）・SQL Server の GuidKey と beyond-charset（Pending）・PostgreSQL・MySQL・Oracle の EF Core 版の beyond-charset（受け入れ）・PostgreSQL の byte と符号なし・sbyte の列と Oracle の Guid・TimeSpan と符号なし・sbyte の列（受け入れ＝型マッパーに対応する型が無い）・TimeSpan と beyond-range（SQLite・MySQL・SQL Server の EF Core 版は受け入れ。PostgreSQL の EF Core 版も作る）・EF Core（SQLite）の TimeSpan の順序比較（受け入れ）・MySQL の DateTimeOffset（受け入れ＝型マッパーに無い）・EF Core（SQLite）の DateTimeOffset の順序比較（受け入れ）・SQL Server 以外の DateTimeOffset と beyond-scale（受け入れ＝小数秒の桁を宣言する列は SQL Server の単位だけ）・null を含む IN と beyond-range（作るのは PostgreSQL の time の値オブジェクトの単位だけ。SQL Server の QuickER 版は Pending、ほかは受け入れ＝範囲を検証しない値オブジェクトは TimeSpan だけ）・SQLite の Single と beyond-precision（受け入れ＝SQLite の型マッパーは単精度の型を持たない）。
- mutation 実証済み。

## カルチャのガード

規則：書き出す文字列（DDL・同期スクリプト・型の表記・生成コード・エクスポート・ツールの応答）は、書式のカルチャに依らず同じ。

- 数値・日時をそのまま補間すると、スウェーデン語（sv-SE）の負号 U+2212・タイ語（th-TH）の仏暦がそのまま出る（負のスケールの `numeric(10,−2)` はデータベースが断る・日付が 2569 年になる）。書き出す数値・日時は `string.Create(CultureInfo.InvariantCulture, …)` か `ToString(…, CultureInfo.InvariantCulture)` で書く。
- 大文字小文字を無視する正規表現は `RegexOptions.CultureInvariant` を併せて付ける。`new Regex` の静的なフィールドは型を初めて使った時点のカルチャで作られ、トルコ語の Windows では `AUTOINCREMENT` が `autoincrement` に一致しない（SQLite の再構築の警告が `AUTOINCREMENT`・`DEFERRABLE`・`WITHOUT ROWID`・`STRICT` を落とし、モックの検証が `@IMPORT` を見落とす）。`[GeneratedRegex]` は実測では tr-TR でも一致したが、同じ規則に含める。
- アナライザの設定：CA1304・CA1309・CA1310・CA1311 を警告（＝エラー）にする。CA1305・CA1307 は入れない（理由は `.editorconfig` のコメント）。
  - CA1305 を src で有効にすると診断が多く出るうえ、文字列への素の補間（`$"…"`）と連結を診断しない（診断するのは `string.Format`・`ToString()`・`Convert` と `StringBuilder.Append` / `AppendLine` へ渡した補間など）。入れずに `SourceRuleTests` の規則 `numeric-interpolation-culture` で数える。
  - テストで翻訳器が受け付ける・断る呼び出しの形そのもの（式木の `Equals(string)`・`ToUpper()`）を確かめる箇所だけ、理由つきの `#pragma` で抑える。
- 生成コード（ランタイムのパッケージ用ソースとフィクスチャ）は、先頭の `// <auto-generated />` と `.g.cs` の名前でビルドのアナライザから外れる。`GeneratedCodeCultureAnalyzerTests` が同じ 4 規則を `generated_code = false` の設定で掛け、診断を理由つきの既知の一覧（いまは空）と厳密に照合する。アナライザは src と同じ SDK 同梱の DLL で、テストの csproj が `@(Analyzer)` の場所を AssemblyMetadata で渡す。
- これらの規則は式木の中の呼び出しを診断しない（翻訳される比較なので多重定義を変えられない）。簡易 DSL と手書きの LINQ の条件のインメモリでの比べ方は、実行器の `PredicateComparisonRewriter` が `string.StartsWith(string)` / `EndsWith(string)` を序数の多重定義へ書き換えて揃える。`Contains(string)` と値オブジェクトの文字列一致は元から序数（docs の「インメモリは序数」）。
- 正規表現の数字は `[0-9]` で書き、`\d` は `RegexOptions.ECMAScript` を付けたときだけ使う。.NET の `\d` は全角などの Unicode の数字にも一致し、インバリアントの数値の解析は ASCII しか読まない。SQL Server の型の表記の正規化と型カタログが `FormatException` で落ち、`SqlTypeText.IsSafe` は DB が断る `varchar(５０)` を安全とみなす。
- Excel 定義書の `UQ{n}` は、後ろに Unicode の数字が続けば一致させない（`UQ1２` を `UQ1` と読まない）。
- 名前の並びで決める値（`SchemaSignature` のテーブルとリレーション）は序数で並べる。カルチャが等しいとみなす合成済みの文字と分解形・ソフトハイフンの有無だけが違う名前は、既定の比較では入力の順が残って置き換えの確認が余計に出る。
- 数値の補間のガード（`SourceRuleTests` の規則 `numeric-interpolation-culture`・見つける形は `Guards/Finders/CultureDependentText`）：`QuickER.Provider*` と `QuickER.Dialects` を `SourceSymbolScan` で組み、`ScanNodes` で条件コンパイルのどの分岐も読む。補間の穴と文字列の連結の被演算子のうち、型が数値（整数・decimal・double・float）か日時（DateTime・DateTimeOffset・DateOnly・TimeOnly・TimeSpan。Nullable も）のものをシンボルで数え、第 1 引数が `CultureInfo.InvariantCulture` の `string.Create` の中は数えない。ファイルと件数で理由つきの既知の一覧と厳密に照合する。
  - 理由の分類は「利用者向けの文言」「例外のメッセージ」「負にならない値」。いまは「負にならない値」の 1 件だけ（プロセスの外へ出ない `QueryParameterTypeResolver` の仮の列名）。照合のキーの部分の長さは `SignatureText.Part` が `InvariantCulture` で書く。
  - 書き出す型の表記（取込の `FormatDataType` と 5 方言の型カタログ・SQL Server の型の表記の正規化）・同期スクリプトの見出し・接続文字列のポート・SQLite の取込の外部キー名・Oracle の説明の `CHR(n)`・識別子の上限の英語の表記（例外文と MCP の注意文）は、一覧に載せず `string.Create` へ直した。
  - 整数の書式がカルチャで変わるのは負号だけ（.NET は数字を置き換えず、既定の書式は桁区切りを入れない）。直した箇所はどれも負の値でだけ食い違う。カタログは負の長さを返さない。
- その他のガード：
  - `CultureInvariantDialectOutputTests`：5 方言の型の解析と変換と正規化を、`CultureScope.Cultures`（tr-TR・de-DE・ja-JP・sv-SE・th-TH）でインバリアントと照合する。DDL・同期スクリプトは `DialectDdlTableTests` の全行に掛かる自動の照合が、同じカルチャでインバリアントと同じことを確かめる（固定フィクスチャの定義と方言の型の選択肢を載せた図は `DialectDdlRows.Culture.cs` の行）。`CultureInvariantDialectOutputTests.ImportedTypeSpelling_IsCultureInvariant` は、取込が DB のカタログから型の表記を組み立てる関数（SQL Server・Oracle の `FormatDataType`・PostgreSQL の `NormalizeFormatType`・MySQL の `MySqlTypeNotation.Normalize`）へ、負の値を含む長さ・精度・スケールの組み合わせを総当たりで流す（SQLite は宣言の型をそのまま入れるので対象に無い）。
  - `CultureInvariantGenerationTests`：生成物の全ドリフトテストを各カルチャで流し直す。
  - `CultureInvariantExportTests`：SVG の出力。Mermaid・DBML・HTML・Excel の出力と、Mermaid・DBML・Excel・C# リバースの取込は、形式の往復のエンジンのカルチャの代表の形（`FormatRoundTripTests.CultureProbe_IsInvariant`・形の行 `fixture-generated`・`culture-turkish-i`）。
  - `CultureInvariantToolOutputTests`：MCP の要約・変更系ツールが保存する図。名前付きクエリの一覧は `QueryToolFormatterTests` の行 `formatter-listing-is-culture-invariant-english`。
  - `SourceRuleTests` の規則 `regex-ignore-case-culture`・`regex-digit-classes`（候補の数の下限 `Floor` つき）：src の `RegexOptions.IgnoreCase` を含むビット和に `CultureInvariant` があることとインラインの `(?i` が無いことの構文木の全数走査と、文字列リテラルの `\d`（奇数個の `\` に続く `d`）が `ECMAScript` の付いた呼び出し・属性の引数の外に無いこと。
  - 全角の数字：`DialectTypeTableTests` の `fullwidth-*` の行が、全角の数字を含む型の表記を 5 方言の型カタログ・型マッパー・正規化と `SqlTypeText.IsSafe` へ流し、例外にならず数字として読まないことを確かめる。`FullWidthDigitTypeNotationTests` が型トークン・長さだけの違いの判定・Mermaid の型の復元・Excel の `UQ` 番号で同じことを確かめる。
  - `GeneratedCodeCultureAnalyzerTests`：ランタイム 7 本と全フィクスチャ。自己検査は、auto-generated の印のあるソースで 4 規則が出て式木の中では出ないこと。
  - `InMemoryStringMatchOrdinalTests`：値オブジェクトの有無 × カルチャで、手書きの LINQ の前方・後方一致を SQLite の QuickER 版 Repository とインメモリで照合する。簡易 DSL の LIKE は `DslConditionFuzzTests`（網羅の単位 `DslFuzzUnits.Coverage`・`DslFuzzUnits.PlainCoverage` の序数の値と、序数のクエリ KO0〜KO3 だけをインメモリの範囲で ja-JP・tr-TR にも周回する）。
  - `SchemaSignatureTests` の並び順の 2 件。`MockOutputsTests`（行 `resume-revision-timestamp-culture-invariant`）と `ClipboardImageAttachmentReaderTests` の各カルチャの日時。
  - `FreshContextStaticTests`（表 `table:FreshContextStatics`）：`QuickER.Provider.dll` を行ごとに新しい読み込みコンテキストへ読み込み直し、tr-TR の下で型を初期化した実挙動を見る（再構築で失われる属性の検出・型表記の語・表のキーの比較・正規型のトークン）。読み込み直したアセンブリは回収までほかのテストから同じ名前の写しとして見えるので、非並列のコレクション `IsolatedAssemblyLoadTestCollection` で走らせ、回収を確かめてから戻る。WPF を含むアセンブリは読み込み直さない（pack URI が写しへ解決され、全件実行でだけウィンドウの `InitializeComponent` が失敗する）。
  - `CultureInvariantRuntimeTextTests`：同期のキーのテキストの decimal（`SyncKeyText.FormatDecimal` / `ParseDecimal` / `WithoutDecimalExponent`）と SQLite の `PRAGMA busy_timeout`（`SqlConnectionFactory`・`SqliteBusyTimeoutInterceptor`）を各カルチャで。組み立てる側で InvariantCulture を渡しているのを固定するだけ。
- src に `ToUpper()`・`EndsWith(string)`・`InvariantCulture` の比較を書くと、4 規則ともビルドが止まる。mutation 実証済み。
- ガード：`rule:regex-ignore-case-culture`・`rule:regex-digit-classes`・`rule:numeric-interpolation-culture`。

