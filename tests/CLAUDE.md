# tests

どのテストを書くとき・直すときにも当たる規則の索引。`tests/` のどのファイルを読んでも自動で読まれる。
テストの構成（2 つのプロジェクト・フォルダ・Docker の要るテスト）はルートの `CLAUDE.md`「テストの構成」、テストの土台（エンジン・台帳・ガード）は `tests/QuickER.Tests/TestSupport/CLAUDE.md`、実 DB と生成コードのテストは `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md` と `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md` にある。
「→」の先の詳細のファイルは自動では読まれないので、規則に当たる作業をする前に読む。

## 設計判断と不変条件の索引

### どのテストにも当たる規則
- **テストの土台は共有の部品（`GeneratedCodeCompiler`・`RuntimeReferenceSet`・`TwoHostToolHarness` ほか）を通す**：写しを作ると 1 か所だけ取り残される。→ `tests/QuickER.Tests/TestSupport/CLAUDE.shared-parts.md`「共有の土台」
- **テストの一時フォルダは `TestTempFolder` で作り、親の名前のリテラルと `Directory.CreateTempSubdirectory` を書かない**：写すと消し忘れと失敗の経路での消し損ねが写り、%TEMP% に残りが溜まる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.shared-parts.md`「共有の土台」
- **テストのプロセスの保存先（`AppDataPaths.LocalRoot`）は、入口の `AppDataIsolation` が作れない場所へ差し替える。保存した中身を確かめるテストは自分の一時フォルダを、プレビューを画面に出すテストは `PreviewTestFolder` を渡す**：差し替えないと、`new MainViewModel()` だけのテストが、流した PC の QuickER の自動保存と設定を上書きする。プレビューに渡し忘れると、WebView2 がエラーの窓を出して待ち続ける。→ `tests/QuickER.Tests/TestSupport/CLAUDE.shared-parts.md`「テストの保存先の差し替え」
- **テストで DbContext のプロバイダを指定する呼び出しの直後には `.IgnoreServiceProviderCacheLimit()` を続ける**：EF Core のサービスプロバイダが 20 を超えると関係の無いテストが全件実行で落ちる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.shared-parts.md`「EF Core のテストの構成」
- **テストが作る同期・実装先の一致・翻訳パリティの SQLite の DB は `SqliteLightJournal`（MEMORY・synchronous=OFF）で開く。`PERSIST` にしない**：Windows で既定の接続との混在が `disk I/O error` になる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.shared-parts.md`「SQLite のテストの DB」
- **ソースを走査するガードは条件コンパイルのどの分岐も読む（`ConditionalSourceParse`・`SourceSymbolScan`）。Roslyn のパースを直接呼ぶのは理由つきの一覧だけ**：1 通りのパースだと外れる分岐の禁止呼び出しを見落とす。→ `tests/QuickER.Tests/TestSupport/CLAUDE.source-guards.md`「ソースを走査するガード」
- **テストは MTP で動かし、global.json の `test.runner` と 2 つのテストのプロジェクトをそろえる。ワークフローの `dotnet test` は VSTest だけのオプションを持たない**：混在すると `dotnet test QuickER.slnx` が VSTest のプロジェクトを黙って飛ばし（件数にも出ない）、`--logger` は終了コード 5 でテストを 1 件も流さずに止まる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.ci-nightly.md`「MTP の実行器」

### GUI とスレッドプール
- **フォーカス・キー入力・Activated に左右される GUI テストは `WindowActivationTestCollection` に入れる。合成のマウス・キーの入力を流すテストは `PhysicalInputKeys.Isolate` のスコープで、実際のマウスのボタンか修飾キーが押されている間は待ってからキーの状態の表のボタンと修飾キーを「離れている」に固定する。テストは窓の本当の前面を取りに行かず、窓をアクティブにするときは `TestWindowActivation.ActivateWithinThread` を通す。固定の自己検査は、表に書いた値が途中で消えた回だけ流し直す（`PhysicalInputKeys.RunWrittenTableCheck`）**：並列だと全件実行でだけ落ち、利用者がほかのアプリで押したボタン・修飾キーが WPF のコントロールと KeyBinding の照合に混ざる。書いた値が残った失敗まで流し直すと本物の欠陥を隠し、前面を取ると全件の途中で戻った利用者のクリックでテストの窓のフォーカスが消える。失敗時の状態は `GuiFailureDiagnostics` が書く。→ `tests/QuickER.Tests/TestSupport/CLAUDE.gui-tests.md`「GUI テストの土台」
- **スレッドプールで届く仕事（外部変更の監視の通知・単一インスタンスのアクティブ化の合図・エンジンの破棄）の効果を上限つきで待つテストのクラスは、`ThreadPoolDeliveryTestCollection`（か単独で走る `WindowActivationTestCollection`）に入れて単独で流す**：仕事はスレッドプールの空きを待つので、並列の全件と変異テストの初回で上限を割って時々落ち（破棄は 33 秒の間にも始まらなかった）、変異テストが初回のテストの実行で止まる。→ `tests/QuickER.Tests/TestSupport/CLAUDE.gui-tests.md`「スレッドプールで届く通知を待つテスト」

### 行と水準を足すとき
- **札の対象の表の、減るだけの写し（`row-baseline.json`）に無い行は札を持ち、写しの書き直しは消えた Id を落とすだけで Id も表も足さない。直し残しの受け入れは分岐の軸の台帳（`BranchAxisLedgerEntries`）の項目で、領域の標準の軸の全部に答える**：行 1 本の受け入れでは隣の方言・値の形・入口の枝が黙って残り（3 回目の効果測定で新しい中以上 12 件中 6 件）、軸の問いにある水準を答えで選び落とす（4 回目の 4PE2・4XT2）。写しを書き直しで増やせると札の縛りが消える。→ `tests/QuickER.Tests/TestSupport/CLAUDE.branch-ledger.md`「分岐の軸の台帳と新しい行の札」
- **乱数・総当たりの生成器が、製品は分岐するのに作らない形は、生成器の隣の `{生成器}NotGenerated.cs` に理由つきで宣言する（Accepted / Pending。受け持つ守りが無ければ印 `NotGenerated.Unguarded`）。種を使うエンジンの部分はどれも宣言を持つ**：生成器の XmlDoc の散文だけだと、理由が古くなっても照合されず、作らない形が黙って増える。→ `tests/QuickER.Tests/TestSupport/CLAUDE.dimensions.md`「作らない形の宣言」
- **値の端（水準）の正本は値のプール（`TestSupport/ValuePools/`）で、端の判定は `ValueEdges.Classify` の 1 か所。両アセンブリの全部のエンジンの部分と単体の表は `ValuePoolUseDeclarations` に、値を受ける・受けない・後で棚卸しするのどれかを持ち、値を受ける部分のテストは端の値を直に書かずプールから引く**：直に書いた端はプールの水準を直しても追従せず、エンジンが受けるはずの端を作らなくなっても黙って緑のまま残る（3 回目の効果測定の見逃しの多くは入力の水準の抜け）。→ `tests/QuickER.Tests/TestSupport/CLAUDE.dimensions.md`「値のプール（ValuePools/）」
- **テストの型の静的な初期化は、変異させる範囲の製品の振る舞いを走らせない（製品の関数で作る入力・期待は行を流すときに組むか値で書く）**：変異テストはテストサーバーを変異ごとに作り直さないので、最初に表を触った変異の下の値か型の初期化の失敗が残り、後の変異が偽の Killed になり、毒の入った表の行は流れず、点数が回ごとに動く。→ `tests/QuickER.Tests/TestSupport/CLAUDE.mutation-testing.md`「変異テスト（Stryker.NET）」
