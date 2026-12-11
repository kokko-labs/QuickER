# QuickER.CodeGen.UI

C# コード生成ダイアログの設定とオプションの往復の規則。生成器の側の規則は `src/QuickER.CodeGen.CSharp/CLAUDE.md` を見る。

## 画面に出ていないオプション

- 生成ダイアログで画面に出ていない生成オプションは、設定にも結果にも持ち越さない
- `CSharpGenerationDialogViewModel.ToSettings` は 5 プロパティを、対応する表示条件との AND で書き出す
  - `GenerateRemoteContracts` / `GenerateRemoteServices`：`ShowRemoteContracts`
  - `GenerateOpenApi`：`ShowGenerateOpenApi`（`EffectiveGenerateRemoteServices`）
  - `GenerateSyncSupport`：`ShowSyncSupport`
  - `ExcludeUnboundedBinaryColumns`：`ShowExcludeUnboundedBinary`
- 落とすのは保存値と結果オプションだけ。**画面の値は保持する**（構成を選び直せば元のチェックが見える）
- 隠れたオプションに従う欄も、同じ判定で隠す。サーバー層フォルダの欄（`ShowServerLayerDirectory`）は、`ToSettings` と共有する `EffectiveGenerateRemoteServices`（`ShowRemoteContracts && GenerateRemoteServices`）を読む
  - 素の `GenerateRemoteServices` を読むと、DB アクセス「なし」で HTTP 実装の行が隠れても、チェックが入ったままなら欄だけが残る（生成物は変わらない）
  - ガード：`CSharpGenerationDialogViewModelTests.ShowServerLayerDirectory_TracksRemoteServices`（表示と変更通知）。mutation 実証済み
- ゲートを外すと、以前の構成で付けたチェックが画面に出ていないまま効き続ける
  - リモート対応と同期支援は、生成時エラー（契約が無い／実効方言が sqlserver + sqlite の 2 つでない）で止まる
  - 無制限バイナリ列の除外は、生成物が静かに変わる。`CSharpGenerationModelBuilder` の EditModel 必須判定（`isExcludedUnboundedBinary`）が `GenerateRepositories` のゲート無しにこのオプションを読むため、QuickER 版 Repository を生成しない構成でも、NOT NULL の無制限バイナリ列が必須入力から外れる
- ガード：`CodegenCaseTests` の行 `gui-gate-remote-dropped-no-db-access` / `gui-gate-openapi-dropped-no-db-access` / `gui-gate-sync-dropped-single-dialect` / `gui-gate-exclude-binary-dropped-no-db-access`・`CodegenConfig/Cases`。mutation 実証済み

## 設定の全キーの往復

- 設定（`CSharpGenerationSettings`）の全キーは、生成オプションとダイアログの往復で値を落とさない
- `GenerationSettingsParityTests` と `ParityTests`（行 `generation-settings-keys-match-options`）が、反射で全数を確かめる（キーを足して 1 か所だけ配線を忘れると赤）
  1. 設定と生成オプション（`CodeGenerationOptions`）の公開キーの集合が一致する（出力先の 2 つを除く。`ParityTests` の行）
  2. 全キーを既定と違う値にした設定の `ToCodeGenerationOptions` が、同じ値を渡す
  3. ダイアログへ読み込んで書き戻すと、全キーの値が保たれる。画面に出る構成を 2 通り（QuickER 版 Repository と EF Core）で流し、2 通りで全キーを既定と違う値で通ったことも表明する
- 配線は `ToCodeGenerationOptions`・`ToSettings`・`ApplySettings` の 3 か所で、どれか 1 キーが抜けると赤になる
- mutation 実証済み
- ガード：`parity:generation-settings-keys-match-options`。

## クエリ定義ダイアログの欄の表示と書き出し

- クエリ定義ダイアログは、欄をそのクエリの形で使えるときだけ表示し、使えない形では図へ書き出さない。**画面の値は保持する**（形を戻せば元の値が見える）。上の「画面に出ていないオプション」と同じ考え方
- 表示の判定は `QueryItemViewModel` の表示の印の 1 か所で、XAML の表示・`ToModel` の書き出し・プレビュー・生 SQL の静的検証・確定の前の切れた参照の検査（`QueryDefinitionDialogViewModel.FindDanglingColumnReference`）が同じ印を読む。判定の中身は生成器の規則の関数（`QueryDefinitionRules.SupportsPaging`・`SupportsOrderBy`・`QueryIncludeRules.SupportsIncludes`）を呼び、写さない
  - ページング：`ShowPaging`（リスト・射影）。書き出し・プレビューの take / skip・生 SQL の宣言済みの名前は実効の `UsesPaging`（`HasPaging && ShowPaging`）を読む
  - 並び順：`ShowOrderBy`（簡易 DSL で、リスト・射影・単一）
  - Include と集約をまとめて読む印（`IncludeGraph`。Include のカードの中に置く）：`IsIncludeEditable`（簡易 DSL で、リスト・単一）
  - 射影のフィールドと型名：`ShowProjection`。スカラーの型：`ShowScalarType`
  - パラメータの省略の印：`ShowOmitWhen`（簡易 DSL）。null を許す印：`ShowAllowNull`（生 SQL・手動実装）
- 壊すと：隠れた値が図に残り、保存の前の検証（`QueryDefinitionRules.Validate`）が `PagingRequiresList`・`OrderByRequiresList`・`OmissionRequiresDsl`・`AllowNullRequiresSqlOrManual` で断って、画面に出ていない欄のせいで確定できなくなる（例：並び順を付けた簡易 DSL のリストを手動実装の件数に変えると、並び順の欄が見えないまま確定できない）。表示だけを外すと、使えない欄が画面で編集できて保存で消える
- ガード：`QueryItemViewModelTests.Fields_ShownAndWrittenOnlyWhenUsable`（形の行ごとに、表示の印・書き出した JSON のキーの有無・画面の値の保持・プレビューの引数・保存の前の検証を見る）・`QueryDefinitionDialogViewModelTests.DanglingColumnReference_BlocksOkOnlyWhenFieldShown`（切れた列参照は、並び順・射影を表示する形でだけ確定を止め、隠れる形〔手動実装の件数・生 SQL の一覧・開いた後の切り替え〕では止めずに空で書き出す）・`QueryDefinitionDialogViewTests.Fields_AreVisibleOnlyWhenUsable`（実装方式 × 戻り形の行ごとに、ダイアログを表示して欄の要素を AutomationId で引き、解決した Visibility を値で書いた期待と比べる＝XAML の束縛の取り違えを見る）。mutation 実証済み（書き出しのゲート・プレビューのゲート・実効のページング・表示の印・切れた参照の検査の表示の印を 1 つずつ外す・XAML の欄の束縛を別の印へ付け替える）


## クエリ定義ダイアログのパラメータの参照元列

- パラメータの型の参照元列の選択肢（`QueryItemViewModel.ParameterColumnChoices`）は「なし」→ クエリの表の列（列名だけ）→ ほかの表の列（「表.列」。表は図の並び・列は表の列の並び）。借りられる範囲は `QueryParameterSources`（→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「パラメータが型を借りる列」）で、型の表示とシグネチャのプレビュー（`DeriveParameterToken`）・表の切り替えの掃除・確定の前の切れた参照の検査（`ResolvesParameterSource`）が同じ引き当てを通す。射影フィールドと並び順の選択肢（`AvailableColumns`・`AvailableColumnsWithNone`）はクエリの表の列だけ
- 選択肢は列の Id ごとに 1 つのインスタンス（`ParameterColumnChoice`。表示名は変更通知つき）を使い続け、表を切り替えたら表示名を書き換えて Move で並べ直す（`RebuildParameterColumnChoices`）。図の表と列はダイアログを開いている間変わらないので、集合は変わらない
  - 作り直す（Clear して足す）と、選択中の借りた列が一度 ItemsSource から外れ、ComboBox が null を書き戻して、表を切り替えただけで借りた型が消える（Gui の `CandidateListSync` と同じ理由）
- 表を切り替えたとき、パラメータの参照は図に無い列のときだけ解除する（射影フィールドと並び順はクエリの表に無い列を解除する）。確定の前の検査も、パラメータは図に無い列だけを切れた参照とみなす
- 選択の欄の幅：パラメータの参照元列は列の幅 226（ComboBox は右の余白 6 を引いた 220。スキーマで修飾した表の列 `sales.customers.customer_name` が収まる）・射影フィールドの参照元列は列の幅 170（ComboBox は 164）・省略の印は ComboBox の幅 160。英語の省略の印は "Drop if null" / "Drop if null or empty"（160 に収める）。選択肢の文を長くするか欄を狭めると、文が黙って切れる
- ガード：`QueryItemViewModelTests.ParameterSource_ListsEveryTableAndSurvivesTableSwitch`（並び・表示名・切り替えの後もインスタンスと借りた参照が残る・プレビューの型）・`QueryItemViewModelTests.ChangingEntity_ClearsStaleColumnReferences`（図に無い列だけ解除）・`QueryDefinitionDialogViewModelTests.DanglingColumnReference_BlocksOkOnlyWhenFieldShown`（行 `parameter-borrowed-from-other-table-allows`・`parameter-blocks`）・`QueryDefinitionDialogEntityChangeViewTests.ChangingEntity_WithRealizedWindow_KeepsSelection`（実ウィンドウの ComboBox でほかの表の列を選び、表を切り替えても選択が借りた列のまま残る）・`QueryDefinitionDialogViewTests.ChoiceFields_FitLongestChoice`（欄 × ja / en で、最も長い選択肢を選んだ ComboBox の望む幅が欄の幅に収まる）
