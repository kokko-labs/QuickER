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

## クエリ定義ダイアログの型の判定とプレビュー

- 型の 3 つの欄（パラメータ・射影のフィールド・スカラーの戻り値）の判定と、プレビューの C# の型は `QueryDialogTypes` だけから引く。中身は図の方言の `QueryTypeTokenResolver`（→ `src/QuickER.Provider/CLAUDE.type-notation.md`「型トークン 1 つの判定（QueryTypeTokenResolver）」）と、列の型を解決する型マッパーで、生成と同じ経路を通る
  - 画面に別の対応表を持つと、プレビューの型が生成した宣言と食い違う。借りた列は、型トークンへ読み替えずに列のまま型マッパーで解決する（読み替えると、PostgreSQL の `inet` や配列のように型トークンに無い DB の型の列を見せられない）
- 使えない型の理由は、欄を表示していて、列から型を借りていないときだけ欄の下に出す。借りている間の型の欄は列の DB の型の表記を見せるだけで、型トークンではない
- 使えない型は確定を止めない（フッタの文で場所と、直すまで生成が止まることを知らせる）。止めると、方言を切り替えた図で全部のクエリを直し終えるまで何も保存できない。スカラーの空欄だけは保存の前の規則（`QueryDefinitionRules`）が止める
- 「null・空なら外す」の印を文字列でない型に付けたら、印の欄を表示しているときだけ、パラメータの行の下に理由を出し、フッタでクエリとパラメータを名指しする（`QueryParameterViewModel.OmissionProblem`。確定は止めない。判定は → `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「省略できるパラメータ」）。借りた列も C# の型で見る。フッタは、生成の全体を止める使えない型を先に出す
- プレビューは、使えない型と空欄を `???` で見せ、図の方言を解決できないときは入力のまま見せる。生成コードの修飾名の先頭の `global::` は見せない（診断・API リファレンスと同じ）。メソッド名は生成と同じ関数（`QueryDefinitionRules.ToMethodName`）で整える。値オブジェクトの型とエンティティのクラス名は目安
- フッタはボタンを文より先に置く（`DockPanel` は先の子から場所を取るので、後に置くと長い文がボタンを押し出す）
- ガード：`QueryItemViewModelTests.SignaturePreview_MatchesGeneratedDeclaration`（5 方言 × 戻り形・候補の型の全部・列の型の全部で、プレビューの文が生成した契約の宣言と同じ）・`QueryItemViewModelTests.SignaturePreview_WhileIncomplete`・`QueryDefinitionDialogViewModelTests.TypeProblem_IsReportedWithoutBlockingOk` と `QueryDefinitionDialogViewTests.TypeProblem_IsShownUnderField`（同じ行の表 `QueryDialogTypeProblemRows` を VM と最小の幅の実ウィンドウで流す）・`QueryDefinitionCommandServiceTests.Run_PassesProviderOfDiagramDialect`。mutation 実証済み

## クエリ定義ダイアログの型の候補の欄

- 型の 3 つの欄は、図の方言の候補（`QueryItemViewModel.TypeCandidates`＝`QueryTypeTokenResolver.GetCandidates`）から選ぶか、長さや精度つきの型を手で入れる ComboBox で、共通のスタイル `TypeInput` を使う。欄は手で入れた綴りを変えない。WPF の ComboBox の既定の動きのうち、綴りを変えるものを 3 つ止める
  - 補完を切る（`IsTextSearchEnabled=False`）。入れると、`int` と打った欄が最初の一致の候補に書き換わる
  - 一覧を閉じている間のホイールを欄に渡さず、親へ流し直して外側をスクロールさせる（`OnTypeInputPreviewMouseWheel`）。渡すと、フォーカスのある欄の上で画面を送っただけで型が隣の候補へ変わる
  - 一覧を開いたとき、一覧の選択を今の文字に合わせる（`OnTypeInputDropDownOpened`）。打ち替えても選択は前に選んだ候補のまま残るので、合わせないと同じ候補を選び直しても値にならない。選択を外すと ComboBox が文字を空にするので、文字を戻す
  - `DropDownOpened` はルーティングイベントでなくスタイルから結べないので、欄を足すときは欄ごとに書く
- ガード：`QueryDefinitionDialogTypeInputViewTests.TypeInput_OffersCandidatesAndKeepsTypedText`（欄ごとに、候補・選ぶ・打つ・一覧の開閉・選び直し・ホイールを実ウィンドウで流す）。mutation 実証済み

## クエリ定義ダイアログの右ペインの行の上へ・下へ

- パラメータ・射影のフィールド・並び順の行は、行の ↑・↓ で 1 つずつ動く（`QueryItemViewModel` の `MoveParameterUpCommand` ほか 6 つ。引数は行の VM）。`ObservableCollection.Move` 1 回で動かし、行のインスタンスを変えない。消して足すと、並びの通知が 2 回になって途中の並びが見え、行の欄が作り直される
- 動かした後、パラメータはプレビュー（引数の並び）と確定の可否を、射影のフィールドは確定の可否を求め直す（フッタは先に出てくる使えない型の行を名指しする）。並び順は、並びが出る表示が無いので何もしない
- 上へ・下への可否は行の位置で決まるので、3 つの一覧の `CollectionChanged` で知らせる（足す・消す・動かす・表の切り替えのどれでも変わる）。コマンドごとに書くと、行を足した後に、それまで最後だった行の ↓ が押せないまま残る
- パラメータの行は 2 段（1 段目は名前・参照元列・型・↑・↓・✕、2 段目はリスト・省略の印・null を許す印）。1 段に戻すと、最小の幅で名前の欄が潰れる
- ガード：`QueryDefinitionDialogViewModelTests.Operations_KeepListOrderAndResult` と `QueryDefinitionDialogEntityChangeViewTests.Operations_ShowInRealizedList`（同じ行の表 `QueryDialogOperationRows` の `form-rows-` で始まる行。VM はコマンドで、実ウィンドウは行のボタンで動かし、並び・行の中身・プレビュー・フッタ・全部の行の可否を見る）・`QueryDefinitionDialogViewTests.TypeProblem_IsShownUnderField`（最小の幅で名前の欄に残る幅）。mutation 実証済み

## クエリ定義ダイアログの一覧の並びと作成中のクエリ

- 一覧は表ごとのグループ（鍵は表の Id・見出しは表の名前）を表の名前の順（`QueryDialogTableOrder`：大小無視の序数 → 序数 → 図の並び。図に無い表を指すクエリは先頭）に出し、同じ表の中は `Queries` の並びで出す。並べるのは表示だけ（コードビハインドが既定のビューに `QueryListOrder` を当てる）で、OK で書き戻す並び（`Result`）は `Queries` の並びのまま。表の選択肢（`Entities`）と参照元列のほかの表も同じ比べ方で並べる
  - 表示の並びを `Queries` へ書き戻すと、OK のたびに図のクエリの並び（生成コードのメソッドの並び・`list_queries`）が、利用者が並べ替えていないのに変わる。グループの鍵を表の名前にすると、同じ名前の 2 つの表（手で書いた図）のクエリが 1 つのグループに混ざり、上へ・下へ（表の Id で判定）と食い違う
- 上へ・下へ（`MoveQueryUpCommand`・`MoveQueryDownCommand`）は、選択中のクエリと向きの側で最も近い同じ表のクエリを `Queries.Move` 2 回で入れ替え、間のほかの表のクエリの位置を変えない。消して足すと ListBox の選択が外れる。実行可否の通知は選択の変更・入れ替えの後・`Revalidate` の 3 か所（実ウィンドウでは表の変更が選択を一度外して復元が通知するので、`Revalidate` の通知の漏れは VM の行でしか見えない）
- 「追加」は表を選んでいない作成中のクエリ（`DraftQuery`）を作って一覧の選択を外し、表を選ぶまで `Queries` に入れない。右ペインの対象は `EditingQuery`（作成中 ?? 選択）。表を選ぶと `Queries` の末尾へ入れて選び、選択を先に移してから作成中を外すので、`EditingQuery` は同じインスタンスのまま途中で null にならない（フォームが作り直されない）。ほかのクエリを選ぶ・もう一度「追加」・「削除」・OK で黙って捨てる。図に表が無いときは「追加」を押せない（`CanAddQuery`）
  - 入れると、表の無いクエリが一覧と検証に混ざり、グループの見出しが空になって OK が `QueryDialog_Status_EntityRequired` で止まる
  - コードビハインドの選択の復元は、作成中のクエリがある間は選び直さない。戻すと「追加」の直後に前のクエリが選ばれ、作成中のクエリが捨てられる
- 表が図の表でない間（作成中・図に無い表を指す既存のクエリ）、右ペインは表の欄のほか（名前・説明と 2 枚目以降のカード）を使えない（`QueryItemViewModel.IsEntityResolved` を XAML の `IsEnabled` に結ぶ）
- ガード：`QueryDefinitionDialogViewModelTests.Operations_KeepListOrderAndResult`（行の表 `QueryDialogOperationRows` の行ごとに、表の選択肢の並び・表示の順・書き戻す並びと、どの操作の後も同じ表が続けて並ぶ・上へ・下への実行可否の通知・作成中のクエリと右ペインの対象・追加と削除の実行可否・右ペインの対象の通知）・`QueryDefinitionDialogEntityChangeViewTests.Operations_ShowInRealizedList`（同じ行を実ウィンドウで流し、グループと見出しの並び・ListBox の選択・動かす間に選択が外れない・↑↓ のボタンの `IsEnabled`・右ペインの欄の `IsEnabled`・作成中のクエリが一覧へ入るときにフォームが作り直されない）・`QueryDefinitionDialogViewTests.QueryListButtons_FitPane`（ボタンの並びが ja / en で左のペインに収まる）・`QueryDefinitionDialogViewTests.FormPane_IsCollapsed_WhenNoQuerySelected`。mutation 実証済み

## クエリ定義ダイアログのパラメータの参照元列

- パラメータの型の参照元列の選択肢（`QueryItemViewModel.ParameterColumnChoices`）は「なし」→ クエリの表の列（列名だけ）→ ほかの表の列（「表.列」。表は表の名前の順〔`QueryDialogTableOrder`〕・列は表の列の並び）。借りられる範囲は `QueryParameterSources`（→ `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.md`「パラメータが型を借りる列」）で、型の表示（`DeriveParameterToken`）・表の切り替えの掃除・確定の前の切れた参照の検査（`ResolvesParameterSource`）が同じ引き当てを通す。射影フィールドと並び順の選択肢（`AvailableColumns`・`AvailableColumnsWithNone`）はクエリの表の列だけ
- 選択肢は列の Id ごとに 1 つのインスタンス（`ParameterColumnChoice`。表示名は変更通知つき）を使い続け、表を切り替えたら表示名を書き換えて Move で並べ直す（`RebuildParameterColumnChoices`）。図の表と列はダイアログを開いている間変わらないので、集合は変わらない
  - 作り直す（Clear して足す）と、選択中の借りた列が一度 ItemsSource から外れ、ComboBox が null を書き戻して、表を切り替えただけで借りた型が消える（Gui の `CandidateListSync` と同じ理由）
- 表を切り替えたとき、パラメータの参照は図に無い列のときだけ解除する（射影フィールドと並び順はクエリの表に無い列を解除する）。確定の前の検査も、パラメータは図に無い列だけを切れた参照とみなす
- 選択の欄の幅：パラメータの参照元列は列の幅 226（ComboBox は右の余白 6 を引いた 220。スキーマで修飾した表の列 `sales.customers.customer_name` が収まる）・射影フィールドの参照元列は列の幅 170（ComboBox は 164）・省略の印は ComboBox の幅 160。英語の省略の印は "Drop if null" / "Drop if null or empty"（160 に収める）。型の欄はパラメータ・射影とも列の幅 156（ComboBox は 150。5 方言の候補で最も長い `ansifixedstring(10)` が収まる）。選択肢の文を長くするか欄を狭めると、文が黙って切れる
- ガード：`QueryItemViewModelTests.ParameterSource_ListsEveryTableAndSurvivesTableSwitch`（並び・表示名・切り替えの後もインスタンスと借りた参照が残る・プレビューの型）・`QueryItemViewModelTests.ChangingEntity_ClearsStaleColumnReferences`（図に無い列だけ解除）・`QueryDefinitionDialogViewModelTests.DanglingColumnReference_BlocksOkOnlyWhenFieldShown`（行 `parameter-borrowed-from-other-table-allows`・`parameter-blocks`）・`QueryDefinitionDialogEntityChangeViewTests.ChangingEntity_WithRealizedWindow_KeepsSelection`（実ウィンドウの ComboBox でほかの表の列を選び、表を切り替えても選択が借りた列のまま残る）・`QueryDefinitionDialogViewTests.ChoiceFields_FitLongestChoice`（欄 × ja / en〔型の欄はカルチャに依らないので 1 行〕で、最も長い選択肢を選んだ ComboBox の望む幅が欄の幅に収まる）
