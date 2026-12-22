# TestSupport の詳細：エンジンの核・載せ替え・種の指紋

索引は `tests/QuickER.Tests/TestSupport/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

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

## 種の指紋

- 指紋の要約は機械の環境に依らない：記録は日本語・日本時間の機械で作り、CI は英語・UTC で動く。両アセンブリの指紋のドリフトテストは `SeedFingerprint.Compute` を通し、要約を `SeedSummary.UnderInvariantCulture`（要約を作る間だけ CurrentCulture と CurrentUICulture をインバリアントにする）の中で作る。差分の説明のような resx の文が入っても言語で変わらない。
- ガード：両アセンブリの `EngineSummaryEnvironmentTests`（共有の部品は `SummaryEnvironmentGuard`）。ドリフトテストのクラスに置かない（`CultureInvariantGenerationTests` がドリフトテストのクラスの引数の無いテストを流し直すため）。
  - `Summary_DoesNotDependOnCulture`：全エンジンの先頭 10 種の要約を、外側のカルチャを ja-JP と en-US に切り替えて作り、一致を表明する。切り替わったカルチャの名前も表明する（ICU の無い環境で比べたつもりにならない）。
  - `Summary_HasNoUtcOffset`：要約に日時の時差（時刻の秒・小数秒の直後の `[+-]hh:mm`）が無い。タイムゾーンはプロセスの中で切り替えられないので、赤になるのは時差のある機械だけ。時刻の直後に限るのは、負の TimeSpan（`TimeSpan:-00:00:00.0000010`）を時差と取り違えないため。自己検査は `EngineSummaryEnvironmentTests.UtcOffsetGuard_FlagsOnlyOffsetsOfDates`（負の TimeSpan と要約が書いた DateTimeOffset は通し、往復の書式の Local の日時と DateTimeOffset の時差は名指しする）。
  - `SeedFingerprintTests` の Local の日時と `UnderInvariantCulture` の 2 件。
  - mutation 実証済み。
