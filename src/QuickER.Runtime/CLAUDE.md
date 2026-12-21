# QuickER.Runtime

生成コードのランタイム（スキーマに依存しない固定コード）のうち、方言に依らない共通の規則を書く。
ADO の 2 方言が共有する `EntitySaveMetadata` の規則もここに置く。
方言ごとの細部は各ランタイムの CLAUDE.md に分ける。

## 目次

- 「ランタイムの CLAUDE.md 一覧」：7 パッケージの CLAUDE.md の置き場
- 「生成コードの汎用性」「BulkInsert の契約」：生成コード全体の前提と一括挿入の共通契約
- 「EditModel のロード意味論と検証経路」：確定値が正本・2 ストアのエラー・列テーブル・画面専用の項目と setter の助け・行の編集の打ち切り・保存先の値と参照チェック・一括の一意性検証
- 「rowversion による楽観排他」：ConcurrencyMode と版の扱いの骨格
- 「Save フック」「グラフ取得（IncludeGraph）」：フックの発火規則と Include ツリー
- 「拡張シム層」：`*Core` と拡張面の 2 層・値オブジェクトの鎖・文字列一致の翻訳判定
- 「式の翻訳と NULL 補償」「識別子の引用（生成ランタイム）」「生 SQL バインダ」：SQL への翻訳規則
- 「無制限バイナリ列の除外」：列集合の分割・EditModel・Stream アクセサ
- 「パッケージの依存集合と公開 API 面」「トランザクション失敗経路」：パッケージ契約と Rollback
- 「届かない失敗と結果の分からない書き込み」：届かない判定の分類・直結の書き込みの結果不明の包み
- 「グラフ保存」：書く順・削除した子の外れ方・整合の検査・AcceptSaved・blob 書き込み後の版
- 「重複の事前チェックの NULL の規則」「Include とカスケード削除のキー照合」「更新できる列が無い表の UPDATE」「ドライバが返した値の型変換」：個別の共通規則
- 「接続を指定して行を読み書きする契約（ILocalRowStore）」：同期のエンジンがローカルの行を読み書きする Core の契約
- 「値オブジェクト」：Create / 検証規則 / 型独自入力 / 定義済みインスタンス / GuidKey

## ランタイムの CLAUDE.md 一覧

- `src/QuickER.Runtime/CLAUDE.md`：共通（このファイル）
- `src/QuickER.Runtime.SqlServer/CLAUDE.md`：SQL Server のエンジン
- `src/QuickER.Runtime.Sqlite/CLAUDE.md`：SQLite のエンジン
- `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`：EF Core 共通部品
- `src/QuickER.Runtime.InMemory/CLAUDE.md`：インメモリ基盤
- `src/QuickER.Runtime.AspNetCore/CLAUDE.md`：リモートサーバーの固定エンジン
- `src/QuickER.Runtime.Sync/CLAUDE.md`：双方向同期エンジン

ランタイムの正本は `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/*.scriban`（部品 `_00_HeaderAttributes` 〜 `_11_OpenApi`）で、`src/QuickER.Runtime*/Runtime*.g.cs` はそこから再生成するパッケージ用ソース（手編集禁止）。
部品 12 本とパッケージのフォルダは 1:1 ではない（`_07`〜`_11` は 1 本が 1 つのフォルダに対応し、`_00`〜`_06` の規則は Runtime を中心に SqlServer・Sqlite・AspNetCore のフォルダにもまたがる）。規則はそれを持つフォルダの CLAUDE.md に書き、どの部品の規則をどのフォルダが持つかは `src/QuickER.CodeGen.CSharp/Templates/CSharpRuntime/CLAUDE.md`「部品と読む CLAUDE.md」の表で引く。

## 生成コードの汎用性

- 生成される C# は CommunityToolkit 等の UI フレームワークに依存させない（WPF 以外でも使える設計）。
- Repository 生成は単一キー・アプリ側採番前提（複合キー・DB 自動採番は対象外）。

## BulkInsert の契約

- `BulkInsertAsync` の契約は 4 実装（SqlServer / Sqlite / EF Core / InMemory）で共通にする。
  - null 要素はスキップする（グラフ保存のリスト内 null と同じ流儀）。
  - 戻り値は実際に挿入した行数（スキップ分は数えない）。
  - 空コレクションは接続を開かず 0 を返す。
  - 冒頭で `cancellationToken.ThrowIfCancellationRequested()` を呼ぶ。
  - 各行は持っている外部キーのとおりに書き、呼び出し側のナビゲーションと外部キーを変えない（EF Core は行のナビゲーションを空にして保存し、成功・失敗とも戻す＝`src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「渡したエンティティのナビゲーションを変えない」）。
  - 並べ替えない。QuickER 版は渡した順に挿入するので、自己参照の子が先だと外部キーに断られる（EF Core は依存の順に並べ、インメモリは外部キーを検査しない。docs の BulkInsert の契約が「親を先に渡す」と書く）。
- 正本は `IRepositoryCore.BulkInsertAsync` の XmlDoc。
- バッチ全体の主キー事前検証は InMemory だけの上乗せ。
- ガード：`GeneratedRuntimeParityTestsBase`（SqlServer / EF Core）、実装先の一致のシナリオ `bulk-insert-contract`・`bulk-insert-duplicate-rejects-whole-batch`・`bulk-insert-self-reference-parent-first`・`bulk-insert-navigation-without-foreign-key`・`bulk-insert-navigation-other-foreign-key`・`bulk-insert-navigation-rejected-keeps-navigations`（QuickER 版〔SQLite〕・EF Core・インメモリ）・`bulk-insert-navigation-*`。
- SQL Server の `SqlBulkCopyOptions` は `src/QuickER.Runtime.SqlServer/CLAUDE.md`「BulkInsert のオプション」、SQLite のコマンドの使い回しは `src/QuickER.Runtime.Sqlite/CLAUDE.md`「INSERT コマンドの使い回し」。

## EditModel のロード意味論と検証経路

### 確定値が正本

- 確定値が正本で、`BindingXxx` はその表示投影。
  - Mapper の `ApplyToEditModel` は Entity の値を確定値プロパティへ直接代入する（そのため確定値の setter は `private` でなく `internal`）。
  - `RevertInput()` が入力文字列を確定値から導出する。入力文字列の再パースを経由しないので、`DateTime` の秒未満や `Kind` のように表示形式が表せないものが落ちない（無損失ロード）。
- 行編集のキャンセル（`CancelEdit`）も確定値を正本にする。
  - `BeginEditCore` が確定値を基底の `_valueSnapshot`（`object?[]`・列テーブル順）へ、RowState を `_rowStateSnapshot` へ退避する。
  - `CancelEditCore` は確定値を内部セッターで戻し、`ExecuteRevert(RevertCore)` で入力文字列を導出し直す。取り消した入力が生んだエラーも `RevertCore` の `ClearInputErrors`（入力エラーの全枠）で消える。
  - 復元の順は restore → `ExecuteRevert` → `ClearDuplicateErrors(DuplicateErrorSource.Database)` → `OnCancelEditCore` → RowState。
  - バインディング文字列を戻してセッターに再パースさせると、無損失ロードで保たれた秒未満・Kind を落とす。RowState は Unchanged のままなので、劣化値が黙って保存され得る。
  - 復元はロード（`ExecuteLoad`）の中で走るため、確定値セッターの `!IsLoading` ブロックが動かない。`Database` 枠のクリアを呼ばないと、DB 照合の重複エラーがキャンセル後も残り `Validate()` が永続的に false になる。
  - 写しを古くする入口（読み込み・書いた行の `AcceptSaved`・`AcceptChanges`）は行の編集を打ち切る（このファイルの「行の編集の打ち切り」）。

### カスケード子と削除行

- カスケード子の登録（`ChildLink`）は単一子・コレクションとも遅延アクセサ形にする（`AddChild("X", () => X)` / `AddChildren("Orders", () => Orders)`）。登録時のインスタンスを捕捉しない。
  - `ApplyToEditModel` がコレクションを丸ごと差し替えても、Validate / CollectErrors / HasGraphChanges / AcceptChanges は現在のコレクションを見る。
- コレクション ChildLink の検証は `EditModelCollection<T>.Validate` へ委譲する。親の `Validate(includeChildren: true)` だけで兄弟間の重複検出（`EditModelUniquenessValidator`）まで走る。
- `EditModelCollection` は、削除した同一インスタンスを戻すと削除追跡を解除して RowState を削除前へ復元する（`_removed` は削除前の状態を併記して保持。戻した行を「削除＋挿入」で二重保存しない）。
- 削除追跡（`TrackRemoval`）に載せるのは店に行がある行だけで、新しい行（`IsAdded`）と、足して削除の印を付けた行（`IsDiscardedNewRow`）は載せない。足して印を付けた行を載せると、保存を受け入れる `AcceptRemoved` がほかの追跡の行と一緒に Added にし、その同じインスタンスを戻すと利用者が捨てた行を挿入する。
  - ガード：`GeneratedRuntime/EditModelOps`（段 1 の印を付ける手 → 段 2 の取り外し → 受け入れ → 戻す、の列で画面の意図のモデルと照らす）。mutation 実証済み（`IsDiscardedNewRow` の条件を外すと赤）。
- `RemoveAll` は先頭から削除し、`RemovedItems` がコレクション順を保つ。
- `IsLoading` / `IsReverting` はカウンタにする。フック等からの再入で内側の完了が外側のフラグを解かない。
- 削除マーク行（`IsRemoved`）は検証・エラー集約の対象外にする（読み側フィルタ）。
  - `EditModelBaseCore.Validate` は先頭で true を返す（子への再帰も省く）。`EditModelCollection<T>.Validate` と `CollectErrors` 系は削除行の部分木をスキップする。
  - DB 照合糖衣の共有ボディ `EditModelBaseCore.CheckDatabaseUniquenessAsync` も先頭で `Unique` を返す。漏れると `ValidateUniquenessAsync` は `Duplicate` なのに `CollectErrors` は空、という自己矛盾になる。per-EditModel 側は無変更で、ガードは共有ボディ 1 箇所。
  - エラーストアには触れない。行自身の `HasErrors` / `GetErrors` は残り、削除を取り消して行が復活すればエラーも検証対象へ戻る。マーク時にクリアする方式は、変換エラーがバインディング setter からしか再生成されないため「不正入力が画面に残ったまま Validate が true」の罠を再現する。
  - 保存に使われるのはキーだけなので、削除予定行の変換エラーが保存を恒久ブロックしてはならない（`EditModelUniquenessValidator` の `!IsRemoved` 除外と対称）。
  - ガード：`EditModelRemovedValidationTests`。

### エラーは 2 ストア・チェックごとに分離

- エラーは 2 ストアに分ける。`_errors`（入力エラー＝変換・VO の拒否・必須・OnValidate）と `_duplicateErrors`（重複値。`SetDuplicateError` / `ClearDuplicateErrors` の担当）。互いに触らず、`HasErrors` / `GetErrors` / `CollectOwnErrors` が合成する。
  - 合成結果は必ずリスト化して返す。遅延クエリを返すと、バインディング層が後で列挙する時点でストアが書き換わっており、`Clear` 中の辞書を列挙し得る。
  - ストアを分けるのは、同一プロパティで変換エラーと重複エラーを共存させ、重複解消後の再検証が変換エラーを巻き添えで消さないため。変換エラーはバインディングの setter からしか再生成されないので、消すと不正入力が画面に残ったまま `Validate` が true になり、旧確定値が黙って保存される。
- ストア内はさらに「登録したチェック」で分離し、各チェックは自分が付けたエラーだけを付け外しする。
  - `_errors` の項目はチェックごとの枠（private な record struct `InputErrors`＝`Conversion`〔バインディングのセッター〕・`Required`〔必須チェック〕・`Validation`〔OnValidate〕）。口は枠ごとに分ける：セッターは `SetConversionError`（失敗）と `AcceptConvertedInput(name, hasValue)`（成功）、必須チェックは `SetRequiredError` / `ClearRequiredError`、フックは `SetValidationError(name, string?)` / `ClearValidationError`、入力の作り直し（`RevertCore`）は `ClearInputErrors`（全枠）。どの口も自分の枠だけを書き、全口が `ReplaceInputErrors` を通る（全枠が空でエントリを除く・枠の中身が変わったときだけ `ErrorsChanged`）。
    - 1 プロパティ 1 エラーだと、`OnValidate` が案内どおり外す（旧 `SetError(name, null)`）と変換エラーが消えて `HasErrors` が偽になり古い確定値が黙って保存され、同じ `Validate` の中で必須チェックが付けたばかりの未入力エラーも消え、フックが付けると変換エラーの文言を上書きして隠す。旧 `SetError` / `ClearErrors` は持ち主を見ずに消す口だったので、消して枠ごとの口にした（旧い呼び出しはコンパイルで止まる）。
    - 報告の順は 変換 → 必須 → フック（`InputErrors.Messages()` の 1 か所）。変換の枠がある間は必須の枠を報告しない（変換できない文字列が入っている欄を「必須です」で塗り潰さない。変換に失敗すると確定値は前の値＝新しい行なら null のままなので、必須の所見は古い値についての話になる）。必須の枠は保ち、変換エラーが消えればまた報告する。フックの枠は変換エラーがあっても報告する。
    - セッターは変換に成功したら変換の枠を外し、確定値が null でなければ必須の枠も外す（必須の所見は列の確定値だけで決まるので、値が入った時点で古いと分かる。外さないと値を入れたのに次の `Validate` まで「必須です」が残る）。空欄（確定値が null）では必須の枠に触らない（付けるのは `Validate`）。フックの枠は外さない（フックの条件は列をまたぐことがあり、セッターには古いかが分からない）。
    - 必須チェックは値が入れば `ClearRequiredError` で自分の枠だけ消す（確定値へ直接代入されたケースでも消える）。
  - `_duplicateErrors` の項目はチェックごとのスロット（`DuplicateErrorSource`＝`Siblings`〔コレクション要素どうし〕/ `Database`〔DB 照合〕の 2 枠を 1 プロパティに持つ record struct `DuplicateErrors`）。`SetDuplicateError` は自分の枠だけを書き、`ClearDuplicateErrors(source)` は自分の枠だけを消す。両枠が空になった時点でエントリごと除去する（`Count` が「有無」の判定であり続ける）。
    - 1 プロパティ 1 スロットだと、後から走ったチェックが先の所見を上書きし、取り下げた時点で「もう一方は依然として重複している」事実ごと消える。片方を解消しただけで `Validate` が真になり得る。一括クリアだと、保存直前の `Validate` が直前の `ValidateUniquenessAsync` の結果を消す。
    - 枠の引き当ては switch 式＋既定 throw にする。未定義の `DuplicateErrorSource` は `ArgumentOutOfRangeException`（`ConcurrencyModes.Validated` と同じ流儀）。二分岐の三項演算子では `(DuplicateErrorSource)99` が無警告で Database 枠へ落ちる。
  - 引数なしの `ClearDuplicateErrors()` は全ソース削除で、Mapper のロードだけが呼ぶ（判定対象の値そのものが入れ替わるため）。`RevertInput` は入力エラーのみ担当。
  - 確定値が変われば `Database` 枠はモデル全体で取り下げる（確定値セッターの `!IsLoading` ブロックが `ClearDuplicateErrors(DuplicateErrorSource.Database)` を呼ぶ）。照合したのは編集前の値で、複合制約は構成列すべての組で判定しているため、1 列でも変われば同じモデルの DB 由来所見はすべて無効。`Siblings` 枠は次の検証が判断するので触らない。
  - 照会中に確定値が変わった DB 照合は結果を捨てて `NotConfirmed` を返す。`EditModelBaseCore` の世代カウンタ `_databaseCheckGeneration` を、`Database` 枠の取り下げ（確定値の変更・ロード・CancelEdit・別の照合の開始）のたびに進め、照合は開始時の値と比べて違えば何も登録しない。進める位置は `ClearDuplicateErrorsCore` の早期 return（`_duplicateErrors.Count == 0`）より前にする（まだ何も登録していない照合の途中の編集を拾うため）。ガード：`EditModelValidateUniquenessStaleTests`。
  - `OnValidate` が登録したカスタムエラーはフック側の持ち物で、生成のチェック（必須チェック・セッター・`Validate`）は触らない。消すのは入力を作り直す `RevertInput`（Mapper のロードと `CancelEdit` もこれを通る）だけ。
  - ガード：`EditModelLifecycleTests`・`EditModelUniquenessTests` 系（Lifecycle / Uniqueness / RemovedValidation / RoundTrip / BinaryVo 往復）・`table:EditModelScenarios`（GeneratedFixture の em-input-slot＝枠の付け外しと報告の順・隠し・`ErrorsChanged`・`RevertInput`・セッターが必須の枠を外す形の行 `hook-set-null-keeps-conversion-error`・`hook-remove-keeps-required-error`・`hook-error-on-required-column-survives-required-check`・`required-check-keeps-hook-error`・`hook-set-keeps-conversion-message`・`conversion-masks-required`・`converted-value-clears-required-before-validate`・`required-slot-kept-through-conversion-error`・`same-hook-message-raises-no-errors-changed`・`collect-errors-reports-slots-in-order` ほか。em-input-slot-arm＝セッターの腕ごとの行〔GeneratedFixture の表の 6 行＝値オブジェクトの腕 5 と BinaryVoFixture の EditModel の値オブジェクト＋バイナリの腕 1、InMemoryFixture の表の値オブジェクトでない腕 7 行〕が同じ手順 `EditModelInputSlotArms.Run` を流す）。mutation 実証済み（枠の口・隠し・`ErrorsChanged` の変化の判定・`RevertCore`・セッターの必須の枠の外しと各腕の 24 種がどれも赤）。

### コレクション内の重複の比較子

- コレクション内の重複（`EditModelUniquenessValidator.ValidateCleared`）の比べ方は、全体の既定 `EditModelUniquenessValidator.ValueComparer`（null＝序数の構造の等価）と、EditModel の `protected virtual GetUniquenessValueComparer(constraint, memberIndex)`（既定は全体の既定を返す・生成は上書きしない＝利用者の partial で上書きする）で決める。比較子は削除対象でない先頭の要素から読む（制約と同じ）。
  - 組の比較子（`UniquenessKeyComparer`）は、列ごとに同じ比較子で `Equals` と `GetHashCode` を求める。片方だけを比較子にすると、比較子の下で等しい値（`ABC` と `abc`）が別のハッシュの組に入って重複を見逃すか、構造の等価で等しい値を比較子が断る。
  - どの列も比較子を持たない制約は、状態を持たない共有の構造の比較子を使う（既定の挙動とハッシュは変わらない）。
  - 既製の `EditModelUniquenessValueComparer.ForStrings` は、文字列と値オブジェクトの中身の文字列を渡した比較子で比べ（`Equals` と `GetHashCode` とも）、それ以外の値は構造の等価のまま比べる。
  - 比較子はこのチェックだけに効く。インメモリの `CheckUniquenessAsync` と保存の一意制約は序数のまま（docs に明記）。照合順序と完全には一致しない（SQL Server の末尾の空白など）ことも docs に書く。
  - ガード：`table:EditModelScenarios`（QueryFixture の em-sibling の行 `sibling-comparer-default-case-only-difference-not-duplicate`・`sibling-comparer-global-ignore-case-registers-on-both`・`sibling-comparer-global-null-member-not-duplicate`・`sibling-comparer-global-removed-element-excluded`・`sibling-comparer-global-composite-all-members-match`・`sibling-comparer-global-composite-one-member-differs`・`sibling-comparer-global-restored-returns-default`・`sibling-comparer-per-model-member-ignore-case`・`sibling-comparer-per-model-overrides-global`。全体の既定を変える行があるので、そのテストのクラスは並列に走らない `ProcessWideSettingTestCollection` に入れる。GeneratedFixture の em-sibling-comparer の行 `sibling-comparer-value-object-default-case-only-difference`・`sibling-comparer-value-object-for-strings-unwraps`・`sibling-comparer-value-object-per-member`・`sibling-comparer-value-object-composite-other-member-differs`＝上書きはインスタンスごとなので並列のまま）。

### 生成 ValidateUniquenessAsync

- 生成 `ValidateUniquenessAsync` は EditModel の全列を Entity へ写し、値を運べない列を `uncheckedPropertyNames` で渡す（共有ボディの 4 引数の多重定義が、その列を名指しする違反を捨てる）。
  - 運べない列は、未入力の値型の列（実行時）と EditModel に載らない列（配列・inet＝静的）。
  - 構成列と主キーだけを写すと、カスタムチェックが残りの列を既定値で判定する。未入力の値型の構成列が 1 つでもあるとメソッド全体を true で打ち切り、無関係な制約の照合と DB 照合の所見まで消える。
  - ガード：`EditModelValidateUniquenessExecutionTests`（インメモリで生成→実行）、`UniquenessGenerationTests`、`CodegenCaseTests` の行 `code-postgresql-array-columns-validate-uniqueness-passes-unchecked`（出力の形）。
- 戻り値は `UniquenessCheckResult`（`Unique`・`Duplicate`・`NotConfirmed`）。照会の途中で値が変わった照合を「重複あり」と見分けるため。`bool` だと、何も登録していない偽をコレクションの一括の照合が重複と数えるか一意と数えるかを決められない。

### 保存先の値と参照チェック・一括の一意性検証

- EditModel は保存先の行の値を確定値とは別に 1 行 1 配列で覚える（`EditModelBaseCore<TSelf>._storedValues`・列の表の順）。生成 `CheckReferencesAsync` はこの値で Entity を組んで Repository の `CheckReferencesAsync` を呼ぶ（共有ボディ `CheckStoredReferencesAsync`）。
  - 確定値で組むと、キーや外部キーが参照する代替キーを編集した行が、まだ保存先に届いていない値で照会し、参照する行を見逃すか無関係な行を数える。主キーでない列もすべて写すので、ユーザー定義の参照のフックは保存先の行全体を読む（編集した名前で足しも消しもしない）。
  - 覚えるのは EditModel が保存先と同じ値を持つ 3 つの時点だけ：Mapper の読み込み（`ApplyToEditModel` の列の写しの直後。Added の Entity からの読み込みでは忘れる）・Mapper の `AcceptSaved` の読み戻し（組み立ての後の編集を戻す前）・`AcceptChanges`。どれも行の編集を打ち切るので、覚えた値は行の編集の中で変わらず、`CancelEdit` は戻さない。
  - 忘れるのは行が保存先から消えたとき：削除を保存した `AcceptSaved`（`deletionSkipped` では忘れない）・`AcceptChanges` の削除の腕・取り外した子の受け入れ（`MarkSubtreeAdded`・`MarkDescendantAdded`）。
  - 照会しないのは、覚えていない行・挿入する行（`IsAdded`。読み込んだ後に Added にした行も）・削除の印の新しい行（`IsDiscardedNewRow`）。どれも空のリストを返す。削除の印の読み込んだ行は照会する（削除の前に参照が問題になる行のため）。エラーは何も登録しない。
- コレクションの拡張 `EditModelCollectionRepositoryChecks` は 1 行のチェックを順に呼ぶだけで、実装先に依る答えを持たない。
  - `ValidateUniquenessAsync`：対象は始めた時点の削除の印の無い行。行ごとの結果と返った直後の照合の世代（`DatabaseCheckGeneration`）を覚え、終わりの判定は終わった後のコレクションの削除の印の無い行を 1 回歩いて決める（覚えた結果が無い・世代が動いた・`NotConfirmed` なら未確認）。順位は `Duplicate` → `NotConfirmed` → `Unique`。全行を確かめたときだけ `Unique` にしないと、照会の間に足した行・編集した行を確かめずに保存へ進める。
  - `CheckReferencesAsync`：対象はコレクションに残る削除の印の行（コレクションの並び）→ `RemovedItems`（外した順）。参照のあった行だけを `EditModelReferences<T>` で返し、例外では途中までの結果を返さない。
  - 自分の await は `.ConfigureAwait(true)`（行の間で呼び出し元の文脈へ戻り、行とコレクションを呼び出し元のスレッドで読む）。そのため UI のスレッドで結果を同期で待つと止まる（docs の注意）。一覧 `GeneratedConfigureAwaitGuardTests.CallerContextAwaits` が式の全文と理由を持ち、一覧の外の await は `.ConfigureAwait(false)` のまま。
- どれも助言で、最終の一意性と参照は DB の制約が守る（docs に明記）。
- ガード：`table:EditModelScenarios`（QueryFixture の em-repository-check の行 `stored-key-after-key-edit`・`reload-with-new-entity-forgets`・`marked-added-after-load-not-queried`・`removed-row-queried`・`accept-saved-keeps-pre-edit-values`・`skipped-deletion-keeps-stored`・`held-removed-saved-forgets`・`cancel-edit-keeps-stored`・`collection-unique-row-unremoved-during-run`・`collection-unique-earlier-row-edited-during-later-query`・`collection-unique-duplicate-wins-over-not-confirmed`・`collection-references-held-removed-row-counted` ほか）・`table:EditModelRepositoryCheck`（QuickER 版 SQLite・インメモリ・リモートで同じ行を流す。行 `key-edited-to-unreferenced-counts-stored`・`custom-check-ignores-edited-name`・`removed-row-counted`・`collection-references-removed-and-held-rows`・`collection-duplicate-on-store` ほか）・`EditModelValidateUniquenessStaleTests`・`EditModelValidateUniquenessRemovedTests`・`GeneratedConfigureAwaitGuardTests.CallerContextAwaits_ShouldEachAppearInRuntimePackageSource`。mutation 実証済み（覚える 3 時点・忘れる 4 か所・照会しない 3 つの条件・保存先の値の代わりに確定値で組む・コレクションの対象と終わりの判定と順位・取り消しと例外の伝わり方を 1 つずつ壊した各回で赤。コレクションの一意性検証の対象から削除の印を外す変異は、1 行の照合が削除の印の行を照会しないので Integration の表では等価で、QuickER.Tests の行 `collection-unique-row-unremoved-during-run` が赤にする）。

### 列テーブルと基底ループ

- 生成 EditModel は列ごとの `EditModelColumn<TSelf>` 表（表示名・Binding 名・IsRequired・確定値アクセサ・入力文字列化デリゲート）を持つ。`ValidateSelf` の必須ループ・`RevertCore`・`BeginEditCore` / `CancelEditCore`（基底の `object?[]` スナップショット＝モデルごと再利用・null 許容値型はボクシング）・`RegisterDuplicateError` は、基底実装が表を駆動する。
  - 上記の意味論（SetRequiredError の非上書き・ClearRequiredError の自己分離・CancelEdit の復元順）は、基底へ移っても不変。
  - ストレージモデル（確定値プロパティ・フィールド・Binding setter 本体）は意図的に不変（列テーブルのラムダが実在メンバへアクセスする形。序数配列化は第 2 期候補）。
- Mapper も外枠（ExecuteLoad 開閉・RevertInput・ClearDuplicateErrors・RowState 復元）は基底のテンプレートメソッドで、生成側は `LoadColumns` / `CompleteLoad` の 2 abstract だけを持つ。`RevertInput` と `ClearDuplicateErrors` が列コピーと子ロードの間に挟まる順序を保つため、1 本化しない。
- EditModel の文言フック 4 種（CustomizeRequired/Parse/DuplicateErrorMessage・CustomizePropertyDisplayName）は廃止済みで、`EditModelMessages` リゾルバへ安定キー（propertyName 等）で寄せる。意味系フック（OnValidate / OnBeginEdit / OnCancelEdit / OnEditModelLoaded 等）は存続する。`OnCancelEditCore`（protected virtual）は、生成クラスが partial フックを復元ロードの内側へ差し込むための内部配線で、利用者向け拡張点ではない。

### 画面専用の項目と setter の助け

- 画面専用の項目は、表に列の無い入力。生成 EditModel の partial フック `CollectViewOnlyColumns` が足し、基底の `ComposeEditModelColumns` が列の表の後ろへつなぐ（印 `EditModelColumn.IsViewOnly` は基底が付ける。フックは空のリストを受け取るので列を外せない。プロパティ名・入力のプロパティ名の重複と null の項目は型の初期化で `InvalidOperationException`）。
- 加わるのは画面にかかわるもの：必須のチェック・`RevertInput`（`RevertCore`＝`RevertColumns(includeViewOnly: true)`）・行の編集の写し・重複のエラーの付け先。
- 加わらないのは保存先の行にかかわるもの：保存先の値（参照チェックの Entity の元）・保存の後の読み戻し・Updated への昇格。Mapper の読み込みと保存の読み戻しは `RevertLoadedInput`（`RevertLoadedCore`＝`RevertColumns(includeViewOnly: false)`）を通り、項目の値・入力の文字列・入力のエラーの枠（`ClearRemainingInputErrors` の `keep`）を残す。
  - 壊すと：読み込みが項目を戻すと、別の行を読み込むたびに画面の入力と変換のエラーが黙って消え、昇格に数えると項目を書いただけで行が Updated になって要らない保存が走る。
- setter の助け 6 つ（`SetTextInput`・`SetParsedInput<TValue>`・`SetBinaryInput`・値オブジェクトの 3 つ）は、生成の setter と同じ値・エラーの枠・メッセージを作る。入力のプロパティの名前は `CallerMemberName` で、列の表に無い名前は入力を保存する前に `InvalidOperationException`（`FindBindingColumn` を `AcceptBindingInput` より先に呼ぶ）。解析の失敗の型名は組み込みの型が C# のキーワード・System 名前空間の型が型名・ほかは完全な名前（`ParseTypeName`）。
  - 値オブジェクトの 3 つは `generate_value_objects || runtime_package_export` のときだけ出る。
- ガード：`table:EditModelScenarios` の em-view-only の行（`table-marks-view-only-after-columns`・`required-registers-and-withdraws`・`edit-does-not-promote`・`revert-input-rebuilds`・`cancel-edit-restores`・`mapper-load-keeps`・`accept-saved-keeps`・`accept-saved-with-column-edit-keeps`・`accept-saved-view-only-edit-does-not-promote`・`stored-values-exclude`・`duplicate-error-maps`・`compose-*`・`helper-unknown-binding-refused-before-storing`・`helper-parse-failed-type-names`）と em-helper-parity の行（`helper-parity-*`＝助けと生成の setter を同じ入力の列で書いて、値・エラー・通知・`Validate` の後の状態が一致する）・`MessageCustomizationHookTests.HelperParseFailed_PassesSameArgumentsAsGeneratedSetter`。mutation 実証済み（空の値・型名・値オブジェクトの断り・解析の失敗の分け方・確定値の書き方・列の引き方と引く順の各回で赤）。

### そのほかのロード規則

- バイナリ列のロードは防御的コピーにする。`byte[]` は `(byte[]?)entity.X?.Clone()`、VO 列は `entity.X?.CopyValue()`（`ValueObjectBinaryBase.CopyValue()` が写した配列で同値の VO を作る。VO クラス名を書かないので、分割生成の Mapper が値オブジェクト名前空間へ依存しない）。確定値の直接代入にしたので、Entity と配列を共有しないようにする。
- 日付のみ（canonical トークン `date`）の列は `ToString("d")` で表示する（既定の `ToString()` が付ける "0:00:00" を出さない。VO 列は `X?.Value.ToString("d")`。入力側は無変更）。
- EditModel の親参照ナビは NULL 許容で初期化子なしにする（親を読んだ実体のときだけ Mapper が代入する。読んでいなければ null のままなので `= null!` の「初期化済みのふり」をしない）。カスケード親の実体は `ParentModel`。

### 親参照の EditModel

- Mapper の `CompleteLoad` は、実体が親参照を持つとき（Include で読んだとき）だけ `LoadParentEditModel` で親の EditModel を作って代入する。1 回の読み込みの中で、親の表・鍵の列・キーの値（`byte[]` は内容で比べる）が同じ親は 1 つの EditModel を共有する。
  - 鍵の列は、親の表の主キーが 1 列なら関係に依らず主キー（判定は生成器の `ParentKeyColumnName`＝`RepositoryEntity.HasSinglePrimaryKey`）、主キーが 1 列でない親は関係の親側の列。生成の呼び出しは鍵の列の名前（`keyName`）と値の取り出しを渡し、表のキーは（型・鍵の列の名前・値）。
  - 主キーで引くので、同じ親の行を主キーへの関係と一意な列への関係の 2 本で指す子どうしは 1 つの EditModel を共有する。鍵の列の名前を表のキーに入れないと、違う列の値が偶然等しい別の親の行（主キー 5 の顧客と一意な列の値 5 の顧客）が 1 つの EditModel になり、画面が別の顧客を出す。主キーが 1 列でない親は関係の列で引くので、2 本の関係で同じ行を指しても別々の EditModel になる（docs に明記）。
  - 共有の表は **呼び出しの引数の `EditModelLoadContext` だけが持つ**（`[ThreadStatic]`・静的な場所に置かない）。引数なしの `CreateEditModel`・`CreateEditModels`・`ApplyToEditModel` は呼び出しごとに新しい表を作り、context を受ける多重定義は呼び出し側の表を使う。子の一覧の `CreateEditModels` と入れ子の親へ同じ context を渡す。静的に置くと、例外で終わった読み込みの表が次の読み込みへ残り、別々の読み込みが同じ親の EditModel を共有する。
  - 親は自分の読み込みの前に表へ登録する（親から子へ戻るグラフをそこで止める）。
  - 親の EditModel は表示用で、子の `ApplyToEntity` は実体の親参照に触らない（親の編集は親の Repository でだけ保存する）。子の `HasChanges` に親の編集は数えない。
- ガード：`table:EditModelScenarios` の em-parent の行（`parent-shared-within-one-load`・`parent-shared-by-key-across-instances`・`parent-not-loaded-is-null`・`parent-separate-loads-are-not-shared`・`parent-nested-load-shares-each-level`・`parent-shared-with-explicit-context`・`parent-exception-leaves-nothing`・`parent-equal-values-of-different-key-columns-not-shared`・`parent-same-key-column-shared`・`parent-child-save-does-not-write-parent`）・`CodegenCaseTests` の行 `code-navigation-entity-editmodel-mapper-graph`（`CompleteLoad` の署名と、子の一覧・親へ context を渡す呼び出し）・`code-editmodel-parent-key-by-primary-key`（主キーへの 2 本の関係と一意な列への関係の 3 本とも主キーの名前で引き、主キーが 1 列でない親は関係の列で引く）。mutation 実証済み（表を引かない・表を呼び出しをまたいで静的に共有する・表のキーから鍵の列の名前を外す・主キーでなく関係の列を選ぶ、の各回で赤）。

### 表示用の変換

- Mapper の `CreateDisplayEntity`・`CreateDisplayEntities` は、EditModel を親参照つきの新しい Entity へ変換する。保存の変換（`ApplyToEntity`・`CreateEntity`）と共有するのは列の写し `ApplyColumns`（列と RowState）だけで、保存の変換は親参照を書かず、表示用の変換は保存の組み立ての記録（`AppliedEntity`）を置き換えない。
  - 親参照は、EditModel が親の EditModel を持ち、外部キーが親のキーと合うとき（`ForeignKeyMatches`＝`IncludeKeys.Normalize` で比べる）だけ書き、それ以外は null。親の側は `CreateDisplayParentEntity` で子を組まずに上へだけ辿り、子の方向はグラフ保存が辿る子（`IsGraphSaveChild`）だけを辿る。外部キーか親の側の列が EditModel に載らない関係（`NavigationInfo.ForeignKeyOnEditModels` が偽）は書かない。
  - 共有の表は **呼び出しの引数の `DisplayEntityContext` だけが持つ**（静的な場所に置かない）。同じインスタンスか、新しい行でなければ（型・鍵の列の名前・`IncludeKeys.Normalize` したキー）が同じ行は 1 つの Entity になる。鍵は主キーが 1 列のときだけ（`DisplayKey`）。Entity は辿る前に表へ登録する（循環をそこで止める）。
  - 列と親参照は最初に変換した EditModel から、子はまだ組まれていなければ子を求めて来た EditModel から組む（`BeginChildren`）。インスタンスで見つかった分岐と鍵で見つかった分岐の両方で子を組む。片方を外すと、先に親として組んだ行を後で行として変換したとき子が空のまま残る。
  - 一覧の変換は削除の印の行と捨てる新しい行を外す。単独で渡した根は削除の印でも変換する。
- 壊すと：保存の変換が親参照を書くと親の編集が子の保存で黙って書かれ、表を静的に置くと別々の変換が Entity を共有し、外部キーを比べないと外部キーを編集した行に古い親を出す。
- ガード：`table:EditModelScenarios` の em-display の行（`display-parent-first-then-row-same-instance`・`display-parent-first-then-row-same-key`・`display-shared-by-key-first-wins`・`display-parent-null-when-foreign-key-edited`・`display-removed-rows-left-out`・`display-added-parents-shared-by-instance-only`・`display-does-not-replace-save-build` ほか）と em-parent の行 `parent-child-save-does-not-write-parent`・`CodegenCaseTests` の行 `exec-mapper-display-entity-key-shapes*`（幅の違う整数・バイナリのキー・木の外から木の節を指す親参照を値オブジェクトの有無で）・`code-mapper-display-entity-foreign-key-not-on-edit-model`・`compile-full-*`（Repository の契約の無い EditModel と Mapper のコンパイル）。mutation 実証済み（鍵の共有を外す・鍵で登録しない・鍵を正規化しない・鍵の分岐で子を組まない・インスタンスの分岐で子を組まない・外部キーを比べない・外部キーを正規化しない・親で子を組む・削除の印を外さない・新しい行を鍵で共有する・保存の変換で親参照を書く、の各回で赤）。

### 行の編集の打ち切り

- 行の編集（`IEditableObject`）の印は `EditModelBaseCore` の `_editing` で、読み取り専用の `IsEditing` で公開する。印を書くのは `BeginEdit`・`EndEdit`・`CancelEdit` と内部の `AbandonRowEdit()` だけ（setter は持たない）。
  - 変わったときだけ `PropertyChanged`（`IsEditing`）を上げる。3 つのメソッドは、印をコアの前に書き（フックの中からの `BeginEdit` を空振りにする再入のガード）、通知はコアの後の `finally` で上げる。`BeginEdit` の通知を写しの前に上げると通知で変えた値が写しに入って `CancelEdit` で戻らず、`CancelEdit` の通知を復元の前に上げると、受け手は印が下りたのに編集中の値を見る。`finally` なので、フックが投げても印と通知が食い違わない。
  - `AbandonRowEdit()` は編集中のときだけ印を下ろして通知する（読み込み・受け入れのたびに通知を出さない）。
- 写し（確定値と RowState）を古くする入口は、値を戻さずに行の編集を打ち切る：Mapper の読み込み（`ApplyToEditModel` の先頭の明示の `AbandonRowEdit()`）・書いた行の `AcceptSaved`（読み戻し `ReadBackSaved` の先頭）・`AcceptChanges`（先頭）・保存した削除を取り消した行の `AcceptSaved` が部分木を Added にする `MarkSubtreeAdded`（先頭）と、その下の削除の印のある行を捨てる新しい行にする `MarkDescendantAdded` の印のある腕（先頭）。どれも打ち切ってから状態を変える（`AcceptChanges` と同じ順）。子を受け入れる `AcceptChanges` は、単一の子（`ChildLink.ForSingle`）とコレクション（`EditModelCollection.AcceptChanges`）が子の `AcceptChanges` を呼ぶので、子は自分で打ち切る。打ち切らないと、後から届く `CancelEdit` が読み込んだ値・受け入れた状態を古い写しへ戻す（`AcceptChanges` の後の `CancelEdit` が受け入れを取り消していた）。削除を取り消した行では、取り消しが Added を写しの Unchanged・Removed へ戻し、保存が消した行を次の保存が挿入しない（親の削除の下の印のある行は、捨てる新しい行の印が消えて Removed の削除になる）。
- 行が `EditModelCollection` を出る入口も打ち切る：`RemoveItem`（取り外した行）・`SetItem`（置き換えられた行）・`ClearItems`（今ある全部の行）が、削除追跡より前に `AbandonRowEdit()` を呼ぶ。DataGrid や CollectionView は編集中の行を取り外した後でその行の `CancelEdit` を呼ぶので、打ち切らないと取り消しが削除の印（追跡に載せた RowState）を写しの状態（Unchanged・Added）へ戻し、取り外した行が保存で消えずに残るか、新しい行が保存の組み立てに戻る。
- 打ち切らない入口と理由：
  - `ExecuteLoad`・`BeginLoad`：`CancelEditCore` 自身が `BeginLoad` の中で写しを戻すので、ここで打ち切ると取り消しが壊れる。Mapper の読み込みは自分で先に打ち切る。
  - `MarkUnchanged` の直呼び・`MarkAdded`・`MarkRemoved`・`MarkUpdated`・`RowState` の setter：状態の素の操作で、行の編集の中で呼べば編集の一部（取り消しで戻るのが `IEditableObject` の意味）。受け入れの意味は呼ぶ側（`AcceptChanges`・`AcceptSaved`）が持つ。
  - フックが飛ばした行・削除した行の `AcceptSaved`・子を受け入れない `AcceptChanges(false)` の子：状態を変えないので写しは古くならない。
  - `AcceptRemoved` 自身・`ClearItems` が追跡の行を元の状態へ戻す手・削除確定行がコレクションを出る受け入れ：もうコレクションの外の行で、取り外した時点で打ち切ってある。`AcceptRemoved` が追跡の行を Added にするのは `MarkSubtreeAdded` を通るので、取り外した後に始めた行の編集（コレクションの外の行でも `BeginEdit` は呼べる）はそこで打ち切る。
  - `RevertInput`：入力文字列だけを作り直し、写しが持つ確定値と RowState は変わらない。
- ガード：`table:EditModelScenarios` の em-row-edit の行（`begin`・`begin-twice`・`end`・`end-without-begin`・`cancel`・`cancel-without-begin`・`load-abandons`・`load-without-edit`・`restart-after-load`・`accept-saved-abandons`・`accept-saved-skipped-keeps`・`accept-saved-without-edit`・`accept-saved-abandons-child`・`accept-changes-abandons`・`accept-changes-abandons-updated-row`・`accept-changes-without-edit`・`restart-after-accept-changes`・`accept-changes-abandons-children`・`accept-changes-without-children-keeps`・`collection-accept-changes-abandons`・`begin-hook-throws`・`end-hook-throws`・`cancel-hook-throws`・`begin-notifies-after-snapshot`・`cancel-notifies-after-restore`・`remove-abandons-saved-row`・`remove-abandons-new-row`・`remove-without-edit`・`replace-abandons-replaced-row`・`clear-abandons`・`view-edit-item-remove`＝ListCollectionView の EditItem の後の Remove・削除の取り消しの受け入れの `undo-delete-root-abandons`・`undo-delete-root-without-edit`・`undo-delete-child-abandons`・`undo-delete-child-without-edit`・`undo-delete-set-aside-abandons`・`undo-delete-descendant-abandons`・`undo-delete-descendant-without-edit`＝受け入れの後の `CancelEdit` と次の保存の店の行まで見る）・`GeneratedRuntime/EditModelOps`（取り外しの手の後の CancelEdit を画面の意図のモデルと照らす）。mutation 実証済み（打ち切り 3 か所・削除の取り消しの 2 か所・取り外しの 3 か所・通知・変化の判定・通知の位置・`finally`・単一の子の伝搬を 1 か所ずつ外す各回で赤）。

## rowversion による楽観排他

利用者向けの意味論は `docs/code-generation-columns.md`（.ja）の「rowversion による楽観排他」節。ここには実装の骨格と、壊すと静かに回帰する判断だけを書く。

- rowversion 列の有無がそのままポリシー（オプトインなし）。列があれば全バックエンドで版チェックが効き、無い図の生成物・挙動は不変。
- `UpdateAsync` / `SaveAsync` は省略可能引数 `ConcurrencyMode`（`Optimistic` 既定 / `ForceOverwrite`＝明示的 last-write-wins）を受ける。
- 未定義値は入口で fail-fast にする。全 12 実装（ADO / リモートクライアント / InMemory / EF Core の各 Update＋Save×2）が先頭で共有ヘルパー `ConcurrencyModes.Validated` を通し `ArgumentOutOfRangeException` を投げる。内部の 2 値分岐は「Optimistic なら版ガード・さもなくば強制」のままなので、検証がないと `(ConcurrencyMode)99` が黙って強制上書き側へ落ちる。
- 単一 `UpdateAsync` の「行なし＝false」と「版が古い＝`SaveConflictException`」は、実在確認で区別する。`insertWhenUpdateMissing` も同じ線引きにする（行なし→INSERT 切替。版違いは競合。INSERT へ倒すと主キー重複に化ける）。
- `SaveConflictException` は再試行の材料を構造化して持つ。`Reason`（`SaveConflictReason.NotFound` / `Modified` / メッセージのみのコンストラクタ経由は `Unknown`）・`EntityTypeName`・`Key`（2 ファクトリが充填。メッセージ解析を不要にする）。リモートでの復元は `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「クライアントの分類」を参照。
- Save フックの After はコミット前なので旧版が見える。
- `DeleteAsync(id)` は版で守られない（利用者向けの意味論は上記 docs）。
- 同一エンティティに rowversion 列が 2 本以上ある図は生成時の診断エラーにする。版の読み書きは全経路が `FirstOrDefault` で「1 型につき 1 本」を前提にしており、SQL Server も 1 テーブル 1 本しか許さない。黙って生成すると「どちらが版か」が暗黙に決まり、DDL 適用で初めて落ちる。判定は `CSharpTypeInfo.IsRowVersion`（`[StoreGeneratedColumn]` の付与条件と同一）で、列型辞書が確定した後に検証する。
- 主キー列が rowversion の図も同じ検証で生成時エラーにする。DB 採番で INSERT / UPDATE の対象から外れるため、生成 INSERT がキー列を送らず、行の同一性が更新のたびに変わる値に乗り、インメモリ辞書のキーも壊れる。
- VO 併用時（GenerateValueObjects=true）は版プロパティが VO 型（例 `RowVerValue : ValueObjectBinaryBase`）になるため、リフレクション経由の版の読み書きは全経路で開き直す。
  - 書き戻しは `SqlValueObjectActivator.Wrap`（ADO の `OUTPUT` 戻り・`RowVersionCollector.Apply`・InMemory の `StampRowVersion`）。
  - 読み出しは `SqlParameterValue.Unwrap`（InMemory の版比較）。
  - リモートは版の専用の読み書きを持たず、版を列の値の 1 つとして運ぶ（`RemoteEntityGraph.ReadColumnValues`・`WriteColumnValues`。型は `RemoteJson.Options` で直列化する）。
- DB 採番列は EditModel の入力必須にしない。rowversion 列は `IsRequired=false` で、Mapper の Entity へのコピーは「入力があるときだけ代入」（未入力は現在値維持）。さもないと新規行の EditModel 保存が `"{列} has no input value."` で必ず失敗する。
- 既知の制限：他方言に `rowversion` 型が無く対象外／`SqlBulkCopy` は生成値を返せず版未反映／`OUTPUT` 句はトリガーのあるテーブルで使えない（QuickER の DDL はトリガー非生成）／「行なし削除」は ADO 黙認・EF グラフ例外の既存非対称／rowversion 列は `[DbColumnMeta]` トークンなしで C# リバース対象外／生 SQL・バイナリ Stream アクセサは非対象。
- 実装先ごとの細部：QuickER 版 ADO（SQL Server のみ）は `src/QuickER.Runtime.SqlServer/CLAUDE.md`「行バージョンの読み戻しと版の回収」、インメモリは `src/QuickER.Runtime.InMemory/CLAUDE.md`「保存単位のステージング」、EF Core は `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「保存のやり直しと実行戦略」、リモートは `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「保存の応答は列の値を運び位置で突き合わせる」。
- ガード（実 DB）：`ConcurrencyAdoSqlServerRuntimeTests`・`ConcurrencyEfCoreSqlServerRuntimeTests`（Docker）、`ConcurrencyInMemoryRuntimeTests`・`ConcurrencyRemoteInMemoryRuntimeTests`（CI 常時。リモートはインメモリ実体を Kestrel で公開）。VO 併用は `ConcurrencyVo{AdoSqlServer,EfCoreSqlServer}RuntimeTests`（Docker）・`ConcurrencyVo{InMemory,RemoteInMemory}RuntimeTests`（CI 常時）。

## Save フック

利用者向けの意味論は `docs/code-generation-saving.md`（.ja）の「Save フック」節。

- グラフ保存（`SaveAsync` の単一 / 複数の 2 形態のみ）の各操作の前後に処理を差し込む機構。直接 Insert / Update / Delete と BulkInsert は素通り。オプションなし・常時生成で、未登録なら完全 no-op。
- 契約は Core（`ISaveHook<TEntity>`＝両メソッド既定実装付き・`SaveOperation`・`ISaveHookContext`・`ISaveHookRegistry` / `ISaveHookInvoker`）。
- DI 登録は `ISaveHook<T>`（0..N）＋各 `AddGenerated*` の `TryAddScoped<ISaveHookRegistry>`（keyed 版はファクトリで `GetService` を明示）。Repository 基底 / 具象に省略可能な第 2 引数 `ISaveHookRegistry? saveHooks = null`（手動 new は不変）。
- DI なし経路も公式サポートする。`SaveHookRegistry`（`new SaveHookRegistry().Add<T>(hook)` の連鎖でリポジトリのコンストラクタへ渡す）は、追加順に発火して DI 版と同じ意味論にする。型消去した辞書＋型付き `SaveHookInvoker<T>` でリフレクションなし。組み立てはスレッドセーフでないので、リポジトリへ渡す前に全部追加し、以後は読み取り専用にする。
- DI 経路の登録糖衣 `AddSaveHook(services, object hook)` は、インスタンスが実装する `ISaveHook<TEntity>` を全部走査して singleton 登録する（エンティティ型ごとの分岐を登録コードから消す）。1 つも実装していなければ、黙って何も登録しないのを避けるため `ArgumentException`。
- Before は `EntityGraphSaver` の RowState 分岐で発火する（ExecuteAsync 内でないので、update→insert 切替の二重発火を避けられる）。登録順で最初の `SaveHookDecision.Skip` で短絡し、その 1 件を単独スキップする（`HashSet<EntityBaseCore>(ReferenceEquality)` の skip 集合を `AcceptChanges` へ渡し、RowState を据え置く）。整合はフック実装者の責任（削除は子から順なので、「root だけスキップ」は子が消え root が残る。矛盾スキップは FK 制約→例外→全ロールバック）。
- After はコミット前で、同一トランザクションに参加する `ISaveHookContext`（`WriteBinaryColumnAsync`＋ファイル糖衣・`ExecuteSqlAsync`）を受ける。Save と blob / 監査のアトミック性を保つ。context の型は After 対象エンティティ型に束縛する。除外列なし図の WriteBinary は NotSupported。`InsertWhenUpdateMissing` は Before=Update / After=実操作 Insert。
- 実装先の差：ADO は各 DML 直後に After（`SqlSaveHookContext`＝進行中の (connection, transaction) 共有）。EF Core は SaveChanges 後に一括。インメモリは擬似。リモートはサーバー側 DI で発火。
  - EF Core の細部は `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「削除の振る舞いとフックの順」、インメモリは `src/QuickER.Runtime.InMemory/CLAUDE.md`「Save フックのインメモリの差分」、リモート（スキップの応答への伝搬）は `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「保存の応答は列の値を運び位置で突き合わせる」。
- 飛ばした操作の記録と全件必須の断りは `SaveHookSession.InvokeBeforeAsync` の 1 か所だけが行う。
  - Before が `Skip` を返すと、エンティティ・操作・理由・断ったフックの型の名前を記録してから `false` を返し、実装先はその操作をしないだけで自分では記録しない。保存の戻り値 `SaveResult` は保存の終わりに `SaveHookSession.ResultOf` が記録から組む（キーは保存の後の値）。リモートのクライアントは応答の `SkippedRows`（送ったグラフの中の位置・操作・理由）から自分のエンティティを名指して組み直し、`HookTypeName` は null。
  - 全件必須（`SaveOptions.RequireAllOperations`）は、同じ所で記録の後に `SaveOperationRejectedException` を投げる。どの実装先もフックが投げた例外と同じ失敗の道（巻き戻し・ステージングを公開しない）で保存を抜けるので、断る所を実装先ごとに置かない。
  - 全件必須の行の無い削除は、QuickER 版（`ThrowIfNothingDeleted`）・インメモリ（`RemoveStoredRow` と公開時の検証）が NotFound の `SaveConflictException` にそろえ、EF Core は既定と同じく 0 行の文を NotFound にする。削除する行の `Added` の子孫は数えない。
  - 壊すと：実装先ごとに記録すると、同じ保存の `Skipped` の並び・中身が実装先で割れる。断る所を写すと、1 実装先だけが飛ばしたまま書き続け、全件必須の保存が部分的に残る。
  - ガード：実装先の一致のシナリオ（`BackendParityScenarios.RequireAll.cs` の `hook-require-all-*`。理由の値は値のプール `ParitySkipReasons` から引く）・乱数の列の Save フックの規則の全件必須の変種（結果の表の因子 RequireAll・Reason）・SQL Server の 2 者比較のケース `require-all-delete-row-gone-optimistic`・`require-all-delete-row-gone-force-overwrite`・`require-all-cascade-child-gone-optimistic`・`InMemoryStoreAtomicityTests`・`RemoteSaveResponseClientTests`（`Save_SkippedRows_ReportsTheSkipAndKeepsTheRow`・`Save_MismatchedSkippedRows_IsRefused`）。
- EF Core・InMemory・マルチターゲット・UseRuntimePackages と直交する。
- ガード：実装先の一致のシナリオ（`BackendParityScenarios.SaveHook.cs` の `hook-*`、CI 常時）、SQL Server の 2 者比較（`BackendParitySqlServerRuntimeTests` の `hook-*` のケース）、`SaveHook{AdoSqlite,EfCoreSqlite,InMemory,AdoSqlServer,RemoteAdoSqlite}RuntimeTests`。

## グラフ取得（IncludeGraph）

利用者向けの意味論は `docs/code-generation-queries.md`（.ja）の「グラフ取得（IncludeGraph）」節。

- `Query().IncludeGraph()` は、グラフ保存が辿るのと同じ子方向カスケード閉包を Include ツリーへ展開する、per-entity 生成の拡張メソッド（静的クラス `SqlQueryExtensions`）。契約 interface は不変・オプションなし常時生成（Repository 契約が出る構成のみ）。カスケード子を持たない葉は `=> query;` の no-op。
- Include ツリーは「1 ナビゲーション 1 ノード」を不変条件にする。実行器は子コレクションを置換でバインドし（SQLite IncludeLoader / InMemory IncludeAttacher）、SQL Server は同名 JSON プロパティが衝突するため、同一ナビの重複ノードは先行の孫を静かに消すか実行時エラーになる。
  - Include（2 形）/ ThenInclude（2 形）/ AddIncludeNodes の全経路が `SqlQuery<T>.MergeInclude`（internal 静的。判定の単一正本。PropertyInfo 照合は参照一致＋Name×DeclaringType フォールバック）を通って既存ノードへマージする。EF Core 流の分岐 Include（`Include(A).ThenInclude(B)`＋`Include(A).ThenInclude(C)`）が 4 実行器で成立する。
  - `AddIncludeNodes` はツリーをディープコピーして取り込む。デデュープは既存ノードの再利用なので、コピーしないと `IncludeGraph().Include(...).ThenInclude(...)` が生成拡張の static 共有ツリーを変異させ、以後の全クエリを汚染する。
  - 終端メソッドへ渡すプラン（`SqlQuery.BuildPlan`）は、条件・並びのリストに加えて Include の木もノードごとに写す。写さないと、終端の後に同じナビゲーションの Include へ続けた ThenInclude が、渡したプランのノードへ子を足す（同じナビゲーションの Include は既にあるノードを返すため）。ガード：`SqlQueryPlanSnapshotTests`。
- 閉包計算（`CSharpGenerationModelBuilder.IncludeGraph.cs`）が組んだツリーを `SqlQuery<T>.AddIncludeNodes`（infra_visibility）へ直接渡す構造は不変。閉包はナビ宣言順 DFS の edge-skip で、パス上に既出のテーブルへ向かう辺は展開しない。スキップした辺は Info 診断 `CodeGen_Info_IncludeGraphSkippedNavigations` で名指しする。自己参照・相互参照ナビは空のまま返る。
- 実行器 4 実装は無変更。
- ガード：`IncludeGraph{AdoSqlServer,AdoSqlite,EfCoreSqlite,InMemory}RuntimeTests`（3 階層チェーン＋取得→編集→保存の往復。パリティは `IncludeGraphRuntimeTestsBase`）、自己参照 edge-skip の `IncludeGraphSelfReference{AdoSqlServer,AdoSqlite,InMemory,EfCoreSqlite}RuntimeTests`（重複 Include マージ / 兄弟分岐 / 共有ツリー不変性のシナリオを含む）。

## 拡張シム層

利用者向けの拡張レシピ（マーカーへのインターフェイス注入・ルートへのメンバー追加・Repository 契約の既定実装・実装側 protected ヘルパ・拡張メソッド・モード移植性の保証・インターフェイスの線引き）は `docs/code-generation-extending.md`（.ja）の「生成される基底クラスの拡張」節。

### 2 層構造

- 生成コードの基底は、例外ゼロで 2 層にする。実装の置き場が固定ランタイムの `*Core`、利用者が拡張する面が「現行名を名乗る生成 partial」。
  - `*Core`：`EntityBaseCore` / `EditModelBaseCore` / `EditModelBaseCore<TSelf>` / `ValueObjectBaseCore<TSelf, TValue>` / `IValueObjectCore` / `IRemoteRepositoryCore<TEntity, TKey>` / `IRepositoryCore<TEntity, TKey>` / `SqlServerRepositoryCore` / `SqliteRepositoryCore` / `EfCoreRepositoryCore<TEntity, TKey, TContext>` / `InMemoryRepositoryCore` / `HttpRemoteRepositoryCore` / `MapperBaseCore<TEntity, TEditModel>`。
  - 拡張面：`EntityBase` / `EditModelBase<TSelf>` / VO 基底 7 本 / 非ジェネリックマーカー `IValueObject` / `IRemoteRepository<,>` / `IRepository<,>` / バックエンド実装基底 5 本 / `MapperBase<,>`。
- 拡張面はスキーマ依存側のバケット（Entity / ValueObject / EditModel / Repository 契約 / 各バックエンド実装 / Mapper）へ、パッケージ参照モードでも必ず出す。コンパイル済みパッケージのクラスへは partial を書けず、`UseRuntimePackages` の切り替えで利用者の拡張コードが書き直しになるため（層の存在理由）。
- per-型の宣言句は現行名のままにする（`: EntityBase` / `: EditModelBase<X>` / `: ValueObjectStringBase<X>` / `I{E}Repository : IRepository<E, K>` / `{E}Repository : SqlServerRepository<E, K>(…)` / `{E}Mapper : MapperBase<E, M>`）。拡張面を経由して Core へ着地する。
- `*Core` 型は 1 つも `partial` を名乗らない（13 宣言）。拡張面はシム側だけという線引きを言語レベルで担保する。インラインモードで利用者が Core のインターフェイスへ既定実装を書くと、シム側の既定実装とダイヤモンドになり CS0121 を招く。
- 固定ランタイム内の参照は 1 つ残らず Core 名にする（`is IValueObjectCore` 判定・`EntitySaveMetadata` 等の引数型を含む）。固定コードが生成型を参照すると、パッケージ側から生成側の型を見ることになり成立しない。XmlDoc の cref も同じ理由で生成型を指せない（文言化するか新設ヘルパーへ向ける）。
- 固定ランタイム内の派生はシムを通らず Core 直付けにする（`HttpSyncServerSource` → `HttpRemoteRepositoryCore`）。ランタイムは生成型を参照できない構造的必然で、ユーザー partial がそこへ届かないのは正しい意味論。
- 拡張面（`EntityBase`）へ足した読み書きプロパティは列ではない。`[Column]` 許可リスト（列判定）により SQL・`HasSameValues`・列コピーの対象外で、JSON 経路（`ToJson` / `Clone`・リモート転送）にだけ載る。
- `DbContext` は外部型なのでシムを置かない（拡張点は生成される `QuickErDbContext` 自身。元から partial）。
- 層別出力での配置は Entity / VO＝domain、EditModel＝presentation（per-型コードと同じバケットの帰結）。

### 値オブジェクトの鎖

- VO は「共通ルート 1 本＋系統別 6 本」の単一鎖にする。`ValueObjectBase<TSelf, TValue>`（`ValueObjectBaseCore` を継承）を全 VO が必ず通る。
  - 系統別は `ValueObjectOrderedBase` / `ValueObjectStringBase` / `ValueObjectBooleanBase` / `ValueObjectBinaryBase` / `ValueObjectGuidKeyBase`（ルート直下）と、`ValueObjectOrderedBase` 派生の `ValueObjectDateTimeBase`。
  - 系統別 6 本は実装ごと生成側にあり、クラス本体が系統別の拡張点を兼ねる。マーカー `IValueObject` を実装するのはルート 1 本だけ（系統別へは継承で波及）。ルートへ足したメンバーが値の形に依らず全 VO へ届く。
  - 系統別クラスの emit ガードは per-VO コードと同じ `generate_value_objects && render_value_objects`。Runtime 系ファイル・ランタイムパッケージには 1 本も出ない。
- VO の拡張面だけは Core が値引数コンストラクタしか持たないため、転送コンストラクタが構造上必須（空ボディの原則に対する唯一の例外）。
- ランタイム側へ寄せた共有部は 3 型：`ValueObjectComparisons`（非ジェネリック `IComparable.CompareTo` の型不一致 throw と、Ordered 演算子の null 順序比較〔null 最小・両 null 等値〕。生成側の 3 系統は 1 行転送）、`ValueObjectBinaryOperations`（`AreEqual`＝null 扱い＋`SequenceEqual`、`ComputeHashCode`＝`HashCode.AddBytes` で全バイト混合）、`IStringMatchValueObject<TSelf>`（Contains / StartsWith / EndsWith の string 版・TSelf 版 計 6 メンバー。拡張面ではなく機構の契約で、Ordinal 比較と `ArgumentNullException` 契約の正本）。
- TSelf 束縛の static ファクトリ（Boolean の `True` / `False`・DateTime の `Now` / `Today`・GuidKey の `Create()`）はクラスに置くしかない。継承 static だからこそ `IsActiveValue.True` の呼び形が成立する。
- ジェネリック契約 `IValueObject<TSelf>` / `IValueObject<TSelf, TValue>` は名前不変で、拡張面ではない（静的ファクトリ契約でランタイム在住。アリティ 1 の継承元だけ `IValueObjectCore`）。

### 文字列一致の翻訳判定

- 文字列一致の翻訳判定はインターフェイスマップで引く。4 エンジン（Core の `SqlQuery` null 引数ガード・SqlServer / Sqlite の `SqlExpressionTranslator`・EF Core の `ValueObjectStringMethodTranslator`）が共有する。
  - 判定：`call.Method.DeclaringType` が `IStringMatchValueObject<>` を実装し、かつ `GetInterfaceMap(...).TargetMethods` に `call.Method` が含まれる。含まれるかはメソッドハンドルで照合する。
  - 参照の一致にすると、具象 VO 型から引いた MethodInfo（ReflectedType が違う）を認識せず、手で組んだ式木が翻訳できず null の引数も先に断れない。写しは 3 か所（`_05` の 2 つ＝Core の null ガードと `SqlExpressionTranslator`・`_08` の 1 つ）で照合をそろえる。
  - `IsAssignableFrom`＋名前一致にしてはいけない。具象 VO も面を継承実装しているので、利用者が per-VO partial へ書いた自前の `Contains` が中身を一度も実行されないまま列の LIKE へ化ける。
  - TSelf 版オーバーロードも契約に含めるのが必須（含めないと VO 引数の `Contains` が翻訳対象から外れ、実 DB テストが割れる）。EF Core 側は判定が返す閉じた契約の型引数から TSelf を取る。
  - ガード：`ValueObjectStringMatch{AdoSqlite,AdoSqlServer,EfCoreSqlite,InMemory}RuntimeTests`（同じ式を 4 つの実装先へ流す。null の引数は変数で渡す＝定数の null は翻訳器が自分で断るのでガードの写しが見えない）、`SqlExpressionTranslatorStringMatchTests`（両アーム）。

### Repository 契約シムと実装側

- Repository 契約シムの価値は「既定実装が DI 越しに届く」こと。`IRepository<TEntity, TKey>` の partial へ既定実装付きのメンバーを足すと、DI で受け取った `I{Entity}Repository` 参照から（全エンティティ・全バックエンド・デコレータ越しでも）直接呼べる。インターフェイスの既定実装は派生インターフェイス型の参照から見え、`this` へのインターフェイス呼び出しは仮想ディスパッチでデコレータの実装へ落ちる。
  - 追加は既定実装付きに限る。本体のないメンバーは生成リポジトリ全部を壊す（QuickER はその実装を出さない）。
  - シムの `IRepository<,>` は Core だけでなく、シムの `IRemoteRepository<,>` も継承する。リモート面へ足した既定実装が全機能面の参照からも見える（この 2 本目の継承辺が層の要）。
- 実装側は独立 5 枝（`SqlServerRepository` / `SqliteRepository` / `EfCoreRepository` / `InMemoryRepository` / `HttpRemoteRepository`。共通の親を持たない）。用途は per-entity partial の手書き実装が使う `protected` 共有ヘルパの置き場。コンストラクタ引数を正確に転送し、省略可能引数の既定値も写して手動 new の書き味を不変に保つ（VO シムと同じ「空ボディ原則の例外」）。
- インターフェイスを持つ拡張面は Repository 契約と VO マーカーだけ。前者は利用側のアクセス経路がそもそもインターフェイスだから、後者は開ジェネリックの共通ルート `ValueObjectBase<TSelf, TValue>` を非ジェネリック 1 型で束ねる必要があるから。Entity / EditModel / Mapper は具象クラスで持つ単一実装で、対応するインターフェイスは設けない。
- 型ごとの具象クラス（Entity・EditModel・値オブジェクト・Mapper・Repository の実装・HTTP のクライアント）は sealed にする（拡張は継承でなく partial と拡張面で行う。生成の Entity・EditModel が宣言する protected は override だけなので、sealed でも CS0628 にならない）。`QuickErDbContext` だけは sealed にしない（DbContext は継承して構成を足す・テストのダブルを作るのが EF Core の普通の使い方。テスト 2 本が継承している）。ガード：`CodegenCaseTests` の行 `code-extension-shim-inline-surfaces-and-per-type-clauses`・`code-extension-shim-split-surfaces-with-per-type-files`・`code-extension-shim-package-mode-surfaces-without-fixed-infra`・`code-extension-shim-layered-surfaces-in-layer-files`（Entity・EditModel・値オブジェクトの修飾子）・`code-extension-shim-inline-repository-and-mapper-surfaces`・`code-extension-shim-package-mode-repository-and-mapper-surfaces`（`QuickErDbContext` は `public partial`）。
- ガード：`CodegenCaseTests` の行 `code-extension-shim-*`（emit 先と per-型宣言句を、インライン / 分割 / パッケージ / 層別 / マルチ方言で、宣言のシンボルとコンパイルで固定）、`ExtensionShimAcceptanceTests`・`ExtensionShimBinaryAcceptanceTests`・`ExtensionShimRepositoryAcceptanceTests`（実フィクスチャ上で partial 拡張が全 Entity・全 VO・全系統・全リポジトリ・全 Mapper へ届く。Repository は InMemory フィクスチャ＝DB 不要で、既定実装がデコレータ越しに転送されることも実測）。
- `Column` 判定のガード：`ExtensionShimAcceptanceTests` の 2 本（シム追加プロパティは列でない／`[Column]` 付き手書きプロパティは列になる）。

## 式の翻訳と NULL 補償

`Query()` の式木を SQL へ翻訳する `SqlExpressionTranslator`（SqlServer / Sqlite の 2 実装。EF Core は独自の結合へ翻訳）の共通規則。
NULL の扱いは「C# の意味論と同じ」に揃える。揃える相手は EF Core と InMemory（式木をコンパイルして実評価する）。

- 値の側が null になる `==` / `!=` は `IS [NOT] NULL` へ補償する（`SqlExpressionTranslator.VisitComparison`）。リテラル null だけでなく、変数・式の評価結果が null の場合も対象。VO は Unwrap 後で判定する。
  - 補償しないと評価済み null が `col = @p`（@p=NULL）にバインドされ、3 値論理で全行 UNKNOWN になる。実害は一意性チェックの自分自身除外で、主キー未設定の新規行の重複を静かに見逃す。
- 列の側も補償する。非 null 値との `!=` は `(col <> @p OR col IS NULL)` を出力する。素の `col <> @p` は列が NULL の行で UNKNOWN になり静かに脱落するが、C# も EF Core も「NULL は非 null 値と等しくない＝一致」と扱う。列の NULL 許容性は式木から確実に判定できないので無条件補償にする（非 NULL 列では追加した選言が成立しないだけで意味不変）。`==` 側は補償しない。
- 列同士の `!=` は `(a <> b OR (a IS NULL AND b IS NOT NULL) OR (a IS NOT NULL AND b IS NULL))`（EF Core と同形）。C# の「片側だけ NULL は不一致／両側 NULL は一致」に揃える。
- 列同士の `==` も対称に補償する。`(a = b OR (a IS NULL AND b IS NULL))`（EF Core と同形）。素の `a = b` は両側 NULL の行を UNKNOWN で落とすが、C# も EF Core も「両側 NULL は一致」と扱う。
- 列 vs 値の `==` は無補償のまま。「NULL 列は非 null 値と一致しない」で SQL と C# が実際に揃う。
- 否定 `!(==)` / `!(!=)` は演算子を反転して同じ経路へ流す（`VisitComparison(binary, parameters, negate: true)` が先頭で NodeType を入れ替える）。`NOT (...)` で包むと補償の外側に出て、`!(x.Col == v)` だけが NULL 行を落とし `x.Col != v` と結果が割れる。値オブジェクトの順序の否定も補数の演算子へ反転する（`Negated`。下の関係演算子の項）。ほかの順序の否定は、C# の持ち上げた比較が片側 null で偽・その否定が真なので、SQL の側の項ごとに `IS NULL` を足す（`NegatedOrdering`＝`(NOT (比較) OR 左 IS NULL OR 右 IS NULL)`・値の側が null なら `1 = 1`・持ち上げていない比較は `NOT (...)` のまま）。外すと `!(x.Amount > v)` が NULL の行を落とす（6XTA1）。大文字小文字を無視する `Equals` の否定も、`!=` と同じ補いの関数（`NotEqualToValueSql`・`NotEqualOperandsSql`）を通す（`EqualsComparison`。外すと NULL の行を落とす＝6XTA2。null の値との Equals は下の `Equals(null)` の項）。等値・順序・IN 以外の否定は `NOT (...)`（論理演算子を挟んだ複合の否定は docs の既知の割り切り）。ガード：`table:TranslatorParityPredicates`（札 m6-negated-ordering の行・台帳の項目 tl3 の IgnoreCase の否定の行・対照の行 `nullable-decimal-negated-greater-inside-and`）。
  - 利用者が手書きした `operator !`（`UnaryExpression.Method` がある否定。生成の値オブジェクトは `operator !` を持たないので、手書きの値オブジェクト・`[Column]` のプロパティの型だけが持つ）は、単項 Not の入口で operator を宣言した型を名指しした `NotSupportedException` で断る。SQL で走らせられないコードで、列の否定（`[col] = 0`）と読むと operator の意味と割れる（4XT7）。ガード：`table:TranslatorParityPredicates`（行 `vo-is-active-user-not-operator`＝否定でない意味の operator を手書きの部分クラス `TranslatorParityVoFixtureManualImplementations.cs` で足した値オブジェクト・対照 `nullable-bool-cast-not`）。
- 二重否定は単項 Not の入口で畳み込む。オペランドがさらに単項 Not なら、その被演算子をそのまま翻訳して両方の否定を消す。畳まないと `!(!(x != v))` の外側が「オペランドが等値比較でない」ため `NOT (...)` 枝へ落ち、内側の反転と合成されて `NOT ([col] = @p)`（NULL 行脱落）になる。列同士も同様。再帰的に効くので三重以上も畳む。
- IN（コレクション Contains）も補償する。
  - null 要素はパラメータ化せず列の `IS NULL` へ畳む。混在リストは `(col IN (@…) OR col IS NULL)`、その否定は `(col NOT IN (@…) AND col IS NOT NULL)`。
  - NOT IN は null 要素が無くても列側を無条件補償する：`(col NOT IN (@…) OR col IS NULL)`（素の `NOT (col IN …)` は NULL 列の行を UNKNOWN で落とすが、C# も EF Core も「null は非 null 値のリストに含まれない＝否定で真」と扱う。`!=` の列側無条件補償と同じ線引き）。
  - 否定は単項 Not の入口で等値反転と同列に `BuildInClause(negate: true)` へ畳む。
  - 空リストは IN=`1 = 0` / NOT IN=`1 = 1`（定数 `AlwaysFalse` / `AlwaysTrue`）、全 null リストは `IS [NOT] NULL` 単独。いずれも C# の `Contains` と同結論。
- 関係演算子（`<` `<=` `>` `>=`）は null 対応の SQL 対応物が無いので補償せず、パラメータのまま（意図的な線引き。C# の持ち上げた順序比較は片側が null なら偽で、SQL が行を落とすのと同じ答え。否定は真になるので、上の否定の項が補う）。
  - 例外は生成の値オブジェクトの順序の演算子（メンバーを書いた者の判定 `QueryMemberOrigin` が生成の署名と答えたもの＝`IsValueObjectOrdering`。下の「メンバーを書いた者」）。生成の署名でない順序の演算子（手書きの部分クラスが宣言したもの・内包型の値を受ける多重定義）は利用者のコードなので、利用者の `operator !` と同じく名指しの `NotSupportedException` で断る（ガード：行 `vo-name-user-less-operator`・`vo-ratio-user-ordered-raw-*`）。演算子は null を最小・null どうしを等しいとみなす（`ValueObjectComparisons.CompareOrdered`）ので、その順で翻訳する（`ValueObjectOrdering`）：null の値は `col < null`→`1 = 0`・`<=`→`IS NULL`・`>`→`IS NOT NULL`・`>=`→`1 = 1`（値が左なら `Mirrored` で向きを入れ替える）、null でない値は方言の補いを通した比較に、列が小さい側のときだけ `OR col IS NULL` を足し、列どうしは片側だけ NULL の組を足す。順は全順序なので否定は補数（`!(col > v)` は `col <= v`）。外すと NULL の行を SQL の 3 値で落とし、`null` との比較と否定が C# と割れる（4XT2）。ガード：`table:TranslatorParityPredicates`（行 `vo-ratio-*`）・`GeneratedRuntime/TranslatorParityBindings`（台帳の項目 4xt2）。
- 列を含まない bool の部分式は、翻訳の前に評価して `1 = 1` / `1 = 0` へ畳む（`SqlExpressionTranslator.Visit` の入口の `TryFold`）。対象は型が bool で、ラムダの自由な引数を参照しない式。
  - `&&` / `||` は C# と同じく左辺で結果が決まれば右辺を評価せず、定数になった側は簡約する。
  - 畳まないと値どうしの比較が `@p0 = @p1` として送られ、null で全行 UNKNOWN になる。「null なら絞らない」`filter == null || x.Col == filter` が違う行を返す。
  - 畳み込みは列を含む比較より前段で働くだけで、上の NULL 補償は変わらない。
  - 「自由な引数」の判定は内側のラムダが束縛した引数を除く（`ids.Any(i => i > 0)` は値）。
  - `QueryValueEvaluator` は演算子メソッドを持たない `==` `!=` `!` `&&` `||`（と string の `==` `!=`）を直接評価し、この書き方が呼ぶたびに式木をコンパイルしないようにする。
- `Nullable<T>.Value` は `TryColumnName` が列へ剥がす。char を受ける文字列一致は 1 文字のパターンにする。
  - 素の bool の述語（`x.Flag`）と並び替えのキー（`ToColumn`）も同じ `TryColumnName` で読む（`BoolColumn`）。NULL 許容の bool の列の `x.Flag.Value`・値オブジェクトの `.Value` が `col = 1`・`ORDER BY col` になり、その否定は `col = 0` になる（否定の腕も同じ `BoolColumn` で読むので、bool の列にかけた変換は列の変換として訳すか断る）。列の判定（`IsColumn`）だけで読むと `.Value` 越しの bool と並び替えのキーが `NotSupportedException` になる（3 回目の効果測定の XT5）。並び替えのキーは比べる側と同じく変換も扱う（値を変えうる変換は断る）。NULL の行は C# では例外、SQL では NULL として並ぶ（docs）。
- 列どうしの部分一致（`x.Name.Contains(x.Other)`）は IN の判定（`TryGetIn`）に取らない（判定の先頭で `TryGetLike` が当たる呼び出しを外す）。受け手が列の `Contains` はコレクションでなく LIKE。外すと否定（`!x.Name.Contains(x.Other)`）だけが、Visit の並び（LIKE を IN より先に見る）を通らない否定の入口で IN に取られ、受け手の列を評価しようとして `NotSupportedException` になる（XT1）。否定は `NOT (... LIKE ...)` になり、どちらかの列が NULL の行は肯定と否定のどちらにも当たらない（C# はその行で例外）。
- `object` を受ける `Equals(value)` は、値の実行時の型が受け手の型（Nullable を外し、object・インターフェイスへの変換を外した型）と違えば C# で偽なので `1 = 0` へ畳む（否定は `NOT (1 = 0)`。`IsOtherTypeForEqualsObject`）。畳むのは受け手が sealed の型（値型も sealed）のときだけ（ほかの実行時の型が等しくなりうる型は畳まない。生成の列は値型か sealed の型だけで、sealed でない列は手書きの `[Column]` のプロパティだけが持てる）で、型付きの多重定義（`int.Equals(int)`）と null の値は畳まない。畳まないと `x.Id.Equals(10L)` が 10 を持つ行に当たる（XT2）。ガード：`table:TranslatorParityPredicates`（行 `int-key-*-equals-object-long`・`int-key-object-receiver-equals-long`・`nullable-int-equals-object-*`）・`table:TranslatorConversions`（行 `equals-object-*`＝受け手の箱詰め・インターフェイスへの変換の剥がしと、sealed でない受け手の対照）。`Equals(null)`（定数の null・null の変数）は束縛せず、`EqualsComparison` の値の経路で型の違う値の畳みの次に 1 回だけ決める：否定は大文字小文字の区別に依らず `col IS NOT NULL`、肯定は書いたままの受け手が Nullable なら `col IS NULL`・ほかは `1 = 0`（受け手を箱詰めした `((object)x.Amount).Equals(null)` は参照型の受け手）。束縛すると `col = NULL` が UNKNOWN になり、肯定も否定もどの行にも当たらない。静的な `string.Equals(x.Col, v)` と値が受け手の `v.Equals(x.Col)` は受け手が列でないので翻訳できない式として断る。ガード：`table:TranslatorParityPredicates`（行 `equals-method-nullable-null`・`equals-method-nullable-negated-null`・`equals-method-int-negated-null`・`equals-method-string-negated-null-variable`・`vo-ratio-equals-method-negated-null`・`static-equals-negated-null-variable`・`binary-value-equals-method-column`）。
  - 列と列の `Equals(object)` も、箱詰めした側の型が受け手の型と違えば `1 = 0` へ畳む（`x.Id.Equals((long)x.Id)`。`StripTransparent` で読んだ型を `IsOtherTypeForEqualsObject` の型の多重定義へ渡す）。外すと数として比べて全行に当たる（4XT5）。ガード：`table:TranslatorParityPredicates`（行 `int-key-equals-object-own-column-widened`・対照 `int-key-equals-object-own-column-same-type`）。
- 静的な型が `object` の辺を持つ `==`・`!=`（演算子メソッドなし。型は箱詰めを外す前の書いたままの型で、片側だけでも当てる）は C# では参照の比較なので、辺の型の種類（値型の箱・文字列）を見ずに `VisitComparison` の入口の 1 か所で `NotSupportedException` で断る。片側だけ `object` の `x.Name == (object)v` も、C# は相手を箱詰めせずに参照で比べるので同じ（警告 CS0252 の形）。どちらかの辺が `null` の定数なら NULL の検査なので `IS [NOT] NULL` に訳す。バイナリの `x.Data == bytes` は両辺が `byte[]` で当たらない。`Equals` の腕は `EqualsAsComparison` が箱を外した辺で比較を組むので当たらない。外すと、C# が 0 行の比較が値で行に当たる（箱は別のインスタンス、読み戻した文字列は比べる値と別のインスタンス）。ガード：`table:TranslatorParityPredicates`（行 `boxed-decimal-bigint-equals-boxed-value`・`boxed-decimal-bigint-not-equals-boxed-value`・`boxed-name-one-side-object-value`・`boxed-name-equals-boxed-name-value`・`boxed-name-equals-boxed-same-column`、対照 `boxed-nullable-amount-equals-null`・`boxed-nullable-amount-not-equals-null`・`null-equals-boxed-nullable-amount`・`boxed-decimal-bigint-equals-method-boxed-value`）。断りを外すと断る 5 行だけが、値型の箱だけを断る形に戻すと文字列の 3 行だけが赤になる（mutation 実証済み）。
  - 両辺とも列を読まない `==`・`!=` は断らずに C# の真偽へ畳む（`QueryValueEvaluator.TryFoldCondition`）。演算子メソッドが無ければ、左の式の型が `string` でも（片側だけ `object` の形）`object` の参照の比較で畳む。文字列の値の等値で畳むと、内容の同じ別のインスタンスどうしを等しいとみなして全行を返す。ガード：`table:TranslatorParityPredicates`（行 `value-only-string-equals-boxed-other-instance`・`value-only-string-equals-boxed-same-instance`・`value-only-string-equals-boxed-int`・`value-only-boxed-other-instance-equals-string`。札は台帳の項目 m6api-a2-value-only-string-reference）。
- 大文字小文字を無視しない `Equals(value)` で、値が null でなく実行時の型が受け手の型（箱詰めと Nullable を外した型）と同じなら、`Expression.Equal` に組み直して `VisitComparison` へ通す（`EqualsAsComparison`。否定は単項 Not の入口で `!=` へ反転）。`==` と同じ補い（SQL Server の束縛・1 日の外の `time`・SQLite の整数と decimal・否定の NULL の補償）が掛かり、受け手は比べる側と同じ `OperandSql` で読むので日付部品も受け手にできる。`==` を持たない構造体は今までどおりの束縛。引数も `OperandSql` で読み、列か日付部品の引数で型（箱詰めと Nullable を外した型）が同じなら、Nullable で型をそろえた `Expression.Equal` に組み直して列どうしの `==` の補い（両辺 NULL の行も一致・否定は `!=` の補い）を通す（`EqualsAsComparison` の式を受ける多重定義。否定の入口も同じ関数を呼ぶ）。IgnoreCase は今までどおり `LOWER` どうし。string の `Equals` が受ける `StringComparison` は `Ordinal`（`==` と同じく列の照合順序で比べる）と `OrdinalIgnoreCase` だけで、カルチャの 4 つの値（`CurrentCulture`・`InvariantCulture` とその IgnoreCase）は値を名指しした `NotSupportedException` で断る（`TryGetEquals`。5S2T10・ユーザーの判断で利用者を壊す変更。カルチャの規則は DB の照合順序と一致しない。ガード：`table:TranslatorParityPredicates` の行の一覧 `CultureStringComparisonRowIds`）。外すと引数の日付部品が値として評価されて `NotSupportedException` になり、NULL 許容の列どうしの `x.A.Equals(x.B)` が両辺 NULL の行（C# の `Nullable<T>.Equals` では真）を落とす（区切り「QuickER 版の翻訳の取り残し」・台帳の項目 tl3）。ガード：`table:TranslatorParityPredicates`（行 `equals-method-date-part-*`・`equals-object-date-part-argument-other-type`・`equals-method-nullable-columns*`・`equals-method-string-columns*`・`vo-equals-method-other-value-object-column`）・`SqlExpressionTranslatorColumnArgumentTests`（列どうしの Equals の SQL と IgnoreCase の `LOWER`）・`GeneratedSqliteRuntimeTestsBase.Where_SelfColumnEquals_MatchesNullRowsLikeOperator`。外すと素の `col = @p` で束縛され、SQL Server の 1 日の外の `time` が例外、SQLite の decimal が文字列で比べられ、日付部品の受け手が `NotSupportedException` になる（4XT4）。ガード：`table:TranslatorParityPredicates`（行 `time-out-of-day-equals-method`・`time-out-of-day-boxed-receiver-equals-method`・`equals-method-*`・`vo-ratio-equals-method`）・`GeneratedRuntime/TranslatorParityBindings`（台帳の項目 4xt4）。
- インスタンスの Contains を IN にするのは、受け手が Contains の引数の型の `IEnumerable<T>` を実装する（型は変性を使わずに一致で見る）か、非ジェネリックの `IList` で引数が object のときだけ（`EnumeratesValuesOf`）。キーで答えて列挙しても比べる値が出ない受け手（`ILookup.Contains(key)`・`KeyedCollection.Contains(key)`・Hashtable などの非ジェネリックの辞書）は翻訳できない式として断る。外すと下の要素を飛ばす腕が全部の要素（IGrouping・要素・DictionaryEntry）を飛ばし、黙って `1 = 0` になる（区切り fix-binding-m4 のフェーズ 2 の退行）。ガード：`table:TranslatorParityPredicates`（受け手の形の水準 `contains-receiver-*`＝IN の側 3・断る側 4）。
- IN の要素は、実行時の型が比べる側の型（箱詰めと Nullable を外した型・sealed のときだけ）と違えば飛ばす（C# の `object[] { 10L }.Contains((object)x.Id)` は int の行に当たらない）。全部飛べば空リストの枝が決める。外すと数として比べて当たる（4XT5）。飛ばす要素のうち、型の `Equals(object)`（`List<object>.Contains` が呼ぶ要素の側の Equals）が利用者のもの（`QueryMemberOrigin.UserEqualsObject`）は、上書きを名指しして断る（`RefuseUserMember`。.NET と生成の型の要素は今までどおり飛ばす）。飛ばすと、利用者の Equals が行の値と等しいと答える要素を黙って外し、C# が当てる行を落とす。ガード：`table:TranslatorParityPredicates`（行 `boxed-*`・`vo-boxed-list-contains-generated-other-type`・`nullable-float-equals-object-decimal`・`nullable-money-equals-object-double`）・`GeneratedRuntime/TranslatorParityBindings`（台帳の項目 4xt5）。
- 既定でない比較器で比べる IN は、比較器の型を名指しした `NotSupportedException` で断る（`RefuseComparer`）。受け手の比較器は `BuildInClause` で、静的な 3 引数の Contains の比較器は `TryGetIn` で見る（`Enumerable.Contains` は ICollection<T> の自前の Contains を呼ぶので、静的な形でも集合の比較器が効く）。null と `EqualityComparer<T>.Default` は断らず IN にする。`Comparer<T>.Default` を IN にするのは、値そのものの順で比べる型（`IsValueOrdered`＝列挙・数・bool・char・DateTime・DateTimeOffset・TimeSpan・DateOnly・TimeOnly・Guid。Nullable の形は入れない）のときだけで、ほかの型（string・object・値オブジェクト・利用者の IComparable）は型の `CompareTo` が答えるので断る（5XTB3・ユーザーの判断で厳しい側。`Comparer<string>.Default` はカルチャで比べ、合成と分解の "é" を等しいとみなす。ガード：`table:TranslatorParityPredicates`（行 `comparer-contravariant-object-comparer-contains`・`comparer-sorted-object-set-contains`・`vo-ratio-sorted-set-contains`・行の一覧 `ValueOrderedComparerRefusedRowIds`））。静的な Contains を IN にするのは、宣言した型が `Enumerable`・`MemoryExtensions` のときだけで、利用者の拡張メソッドは書いた者の判定で名指しして断り、`Queryable.Contains` など .NET のほかの型の Contains は宣言した型を名指しして断る（5XTA4。ガード：行 `user-extension-contains-static*`・`queryable-contains-over-list`）。静的な 3 引数の Contains は、3 つめの引数の型が `IEqualityComparer<>`・`IComparer<>` のときだけ比較器の断りに通す（`IsComparerParameter`）。断らないと比較器が等しいとみなす値（大文字小文字を無視するなど）と IN が DB の規則で比べる値が割れ、エラーなしに違う行を返す（4XT3）。ガード：`table:TranslatorParityPredicates`（行 `comparer-*`・対照 `comparer-default-*`・`comparer-null-set-contains`）・`GeneratedRuntime/TranslatorParityBindings`（台帳の項目 4xt3）。
- IN にするのは、受け手の `Contains` に答えるメソッドが既定の等値か読める比較器で比べると分かるときだけ（許可リスト・`ContainsComparer`）。答えるメソッドは、インスタンスの呼び出しなら実行時の型が走らせるメソッド（インターフェイスのメソッドは実行時の型の対応表の先、virtual のメソッドは実行時の型の上書き。式木は基底の宣言を名指すので `AnsweringMethod` が `QueryMemberOrigin.Resolve` で引き直す）、静的な `Enumerable.Contains` なら受け手の `ICollection<T>.Contains` を同じく引き直したもの（受け手が `ICollection<T>` でなければ既定の等値で列挙する）。System.Linq の演算子の結果（Where・Select・OrderBy・Distinct・Skip・Take ほか。判定は受け手の実行時の型のアセンブリ）は、答える型を見る前に結果の型を名指しした `NotSupportedException` で断り、`.ToList()` / `.ToArray()` へ案内する（5S2T5・ユーザーの判断で利用者を壊す変更。どう比べるかは .NET が決め、版で変わりうるため。ガード：`table:TranslatorParityPredicates` の行の一覧 `LinqResultRefusedRowIds`＝受け手の形の水準の LINQ の結果と、比較器つきの集合の上の LINQ の演算子の結果）。答えるメソッドが .NET のものでなければ（許可リストの型を継いで `Contains` を上書き・実装し直した利用者の型）、許可リストを読む前に答える型を名指しして断る（5XTB2。ガード：行 `contains-receiver-array-list-overriding-contains`・`contains-receiver-sorted-set-overriding-contains`）。配列は既定の等値。宣言した型で分ける：既定の等値（`List<T>`・`LinkedList<T>`・`Queue<T>`・`Stack<T>`・`ArraySegment<T>`・`ImmutableArray<T>`・`ImmutableList<T>`・辞書の値・`ArrayList`）／比較器を読む（`HashSet<T>`・`SortedSet<T>` とその派生・`FrozenSet<T>`・不変の集合・Dictionary・SortedDictionary・SortedList のキー）／包み（`Collection<T>` とその派生・`ReadOnlyCollection<T>` とその派生・`ReadOnlySet<T>`・ReadOnlyDictionary のキーと値＝中のコレクションで同じ判定）／それ以外は答える型を名指しした `NotSupportedException`（`.ToList()` / `.ToArray()` へ案内）。包みの中と辞書は非公開のフィールド（`items`・`list`・`_set`・`_collection`・`_dictionary`・`_dict`）で読み、読めなければ名指しで断る（.NET の版でフィールド名が変わると、断りすぎの守りの行が赤になる）。`ReadOnlySet<T>` は .NET 8 に無いので名前で見て、`SortedList` のキーと値の型は非公開の入れ子の型なので外側の型と名前で見る。外すと、利用者の型・比較器を包む型の `Contains` が黙って C# と違う行の IN になる（区切り「QuickER 版の翻訳の取り残し」・ユーザーの判断で許可リスト・利用者を壊す変更・台帳の項目 tl2）。ガード：`table:TranslatorParityPredicates`（断る側：行 `comparer-readonly-set-contains`・`comparer-readonly-dictionary-keys-contains`・`comparer-sorted-list-keys-contains`・`comparer-sorted-set-view-contains`・`comparer-interface-set-contains`・`comparer-static-set-contains`・`contains-receiver-user-*`・`contains-receiver-list-subclass-hiding-contains`・`contains-receiver-collection-over-user-list`・`contains-receiver-keyed-collection-same-types`。断りすぎの守り：行 `comparer-default-readonly-*`・`comparer-default-sorted-list-keys-contains`・受け手の形の水準 `contains-receiver-*` の IN の側）。新しく名指す BCL の型は `GeneratedFixedTypeNames.External` に載る（`GeneratedTypeNameDriftTests`）。
- `OrderBy` / `OrderByDescending` は 4 つの実装先とも前の並びの後ろへ足す（`ThenBy` と同じ。LINQ の `OrderBy` のように置き換えない）。同じキーの 2 本目は向きに依らず並びを変えないので、`BuildOrderings` は翻訳した列の SQL が前の要素と同じなら出さない。外すと、同じキーを 2 回並べる問い合わせ（キーが主キーなら呼び出し側の同じ値の並びと重なる）を SQL Server が Msg 169 で断る（区切り「QuickER 版の翻訳の取り残し」・台帳の項目 tl1）。ガード：`table:TranslatorParityPredicates`（行 `ordering-duplicate-key-*`）。
- 比べる 2 つの側は、どちらも書いたままの式（変換を含む）から読む（`VisitComparison` と IN の要素の `TryGetIn`）。
  - 値の側（`EvaluateValue`）は、束縛する値を変えない外側の値の型への変換（Nullable の持ち上げ・失うもの無く広げる暗黙の数値の変換）だけを外し、ほかの変換（明示の変換・char や列挙から数・丸めうる暗黙の変換・Nullable を外す変換）は書いたとおりに評価して束縛する（参照の型への変換は `QueryValueEvaluator` が値を保つものをコンパイルなしに読む）。外した式を評価すると、`x.Qty == (int)ratio` が小数のまま束縛され、char と比べる整数の列が char のまま束縛されて C# と割れる。外す変換を絞るのは、よくある形（Nullable の列と値・広げる値）を式木のコンパイルなしに読むため。
  - 値の側を評価する部品（`QueryValueEvaluator.Evaluate`）は、プロパティを例外を包まない呼び出し（`BindingFlags.DoNotWrapExceptions`）で読み、静的なフィールドの読み取りが型の初期化子の例外を `TargetInvocationException` で包んだら、包みをはがして元の例外を投げ直す。インメモリの比較器の読み取り（`TryEvaluateClosed`）も同じ。包みのまま投げると、C# が同じ式で投げる例外と型が違う。ガード：`QueryValueEvaluatorTests.Evaluate_ThrowingValueSide_PropagatesOriginalException`・`InMemoryByteArrayEqualityTests`（比較器を投げるプロパティ・フィールドから読む形）。
  - 列の側（`TryColumnName`・`TryGetDatePart`・`TryGetLike` の受け手・否定の腕・`BoolColumn` が通す `ColumnConversionsSql`）は、変換を 3 つに分ける（`ClassifyConversion`）。透明（メソッドを持たず、変換先が変換元を受け入れる＝ボックス化・参照の型への広げ・Nullable の持ち上げ、か Nullable を外すだけ）は外す（`StripTransparent`）。数（変換元と変換先がどちらも数の型）は、値を保つ変換（列挙と基の型・C# の暗黙の数値の変換）を外し、列の値を変えうる変換（縮める整数の変換・小数から整数・float から double 以外の小数どうし・符号付きから ulong・符号なしから同じ大きさの符号付き）を、変換を名指しした `NotSupportedException` で断る（docs の既知の割り切り）。不透明（それ以外＝利用者の変換演算子・DateTime から DateTimeOffset・object から列の型への型の確かめ）は、SQL が列の値に繰り返せないので、変換を名指しした `NotSupportedException` で断る（5XTB5・5S2T11・6XTB7・6S2T3・6XTB10）。外すと `(short)x.Id == -1`・`(string)x.Code == "a!"`・`(bool)x.Name`・`x.At >= offset` が変換の無い列と比べて黙って違う行を返す。値の側の型の確かめ（`(List<int>)(object)ids` の受け手）は書いたとおりに評価するので、受け手は IN になる。ガード：`table:TranslatorParityPredicates`（行 `vo-xy-user-conversion-to-string*`・`vo-name-user-bool*`・`column-datetime-to-offset-greater-or-equal`・`user-conversion-date-part-fiscal-year`・`contains-receiver-downcast-from-object`）・`table:TranslatorConversions`。
  - 32 ビット以下の符号付きの列を、値が入る符号なしの型へ符号だけを変える変換（int → uint・short → ushort・short → uint・sbyte → byte ほか。判定は `SignWrapModulus`）は、C# の unchecked の折り返しを `(CASE WHEN col < 0 THEN CAST(col AS bigint) + 2^n ELSE col END)` で書く（2^n は変換先の型の幅。NULL の列は ELSE の枝で NULL のまま。変換は列に近い方から当てる）。素の CAST にはしない（どの方言の CAST も折り返さない）。外して変換の無い列と比べると、`(uint)x.Id == 2147483648u` が int の下限の行に当たらない。ulong への変換を断るのは、折り返した値が bigint に入らず SQL で同じ値を作れないため。比べる符号なしの値は、SQL Server では SqlClient が送れないので bigint で束縛する（`UnsignedAsSigned`・列名の無い腕と列の腕の両方）。ガード：`table:TranslatorConversions`（行 `column-sign-*`・`column-*-ulong-refused`・`column-unsigned-to-same-size-signed-refused`・`bind-columnless-unsigned-as-bigint`）・`GeneratedRuntime/TranslatorParityBindings`（台帳の項目 xt4・述語の表から移した行 `int-column-sign-cast-*`・`in-uint-*-sign-cast-column`・`*-ulong-cast-greater`）。
  - 方言の補い（SQLite の `AsFloatingColumn`・`IntegralDecimalComparison`・SQL Server の `QueryValueFits`）は、外した暗黙の変換の上に掛かるまま。
  - SQLite は、広い型へ変換して比べる整数の列と比べる数を、変換をはがした手前の列の型の範囲で読み、範囲の外の整数と小数を C# の答えへ畳み、範囲の中の decimal・ulong の値を long で束縛する（ulong は同じビットの long で束縛されるので、畳まないと long の上限を超える値が負の数と比べられる）。手書きの ulong の列と ulong の値オブジェクトの列は、順序比較と浮動小数点へ変換して比べる形を断り、並び替えは符号なしの順に書く。詳細とガードは `src/QuickER.Runtime.Sqlite/CLAUDE.md`「式の翻訳（SQLite）」。
  - 整数の列の float への変換（`IsIntegralToSingle`）は値を保つ変換でなく、C# は 2^24 を超える整数を単精度へ丸める。SQL Server は `CAST(col AS real)` と書いて同じに丸め、SQLite は単精度の型を持たないので、その変換をさらに double へ広げる形（`(double)(float)x.Qty`）だけを名指しの `NotSupportedException` で断る（`src/QuickER.Runtime.Sqlite/CLAUDE.md`「式の翻訳（SQLite）」。5XTB4）。外すと SQL Server の `(float)x.Id == 16777216f` が 16777217 の行を落とす。ガード：`table:TranslatorParityPredicates`（行 `wide-column-float-equals`・`wide-column-double-of-float-equals`・`bigint-column-double-of-float-equals`）。
- メンバーを書いた者（`QueryMemberOrigin`）：翻訳器が答えを委ねる演算子・Equals・Contains・変換のメソッドを、.NET のもの・生成のもの・利用者のものに分ける 1 か所の判定で、利用者のものは名指しの `NotSupportedException` で断る（`RefuseUserMember`。Q6）。手がかりは 4 つ。①宣言したアセンブリが .NET の基のアセンブリ（`typeof` で引いた型のアセンブリの集合）。②宣言した型の総称型の定義が `ValueObjectBaseCore<,>`（`typeof` で名指す。インライン出力とパッケージ参照の形のどちらでも同じ型を指すので、パッケージの値オブジェクトも生成と判定する）。③生成の基底（`ValueObjectOrderedBase` の順序の演算子・`ValueObjectBinaryBase` の型つきの Equals）は、生成の署名（引数の型・戻り値・`IValueObjectCore`）のときだけ生成と判定する（同じ型の部分クラスが足した多重定義は利用者）。④virtual のメンバーは実行時の型の上書きへ引き直してから判定する（`Resolve`）。値オブジェクトの等値（`==`・`!=`・Equals・IN）は、型の `Equals(object)` と `IEquatable<T>.Equals` を実行時の型で引き直し、利用者が上書きしていれば断る（`UserEquality`。基底を呼ぶだけの上書きも断る＝Q7）。判定の写しを作ると、入口ごとに利用者のコードを素通しする所が残る。ガード：`table:TranslatorParityPredicates`（行 `vo-xy-user-equality-*`・`vo-xy-user-equals-string-*`・`vo-group-user-equals-*`・`vo-ansi-base-only-equals-*`・`vo-ratio-user-ordered-raw-*`・`user-extension-contains-static*`）・`table:TranslatorConversions`（パッケージの値オブジェクトの行）。
- IN の要素は比べる側と同じく列か日付部品を受ける（`days.Contains(x.At.Value.Date)` は日付部品の IN）。値は列名の無いパラメータになる（SQL Server の束縛は `src/QuickER.Runtime.SqlServer/CLAUDE.md`「SqlParameter の明示型」）。
- LIKE のパターンは列の型の可変長形で束縛する（`SqlQueryParameter.VariableLength`＝nchar→nvarchar・char→varchar）。固定長で束縛するとパターン自体が空白で詰められて一致しない。等号は列の型のまま。
- 日付部品（`x.Col.Year` 等）への変換は、読み出し元の宣言型が `DateTime` / `DateOnly` / `DateTimeOffset`（と各 nullable）のときだけにする。メンバー名だけを見ていると、VO の partial 実装などで `Year` を足した瞬間に日付でない列が `YEAR([col])` へ化ける。該当しない参照は既存の値評価経路へ落ちて `NotSupportedException` になる（明示的に失敗）。
- ナビゲーションプロパティは列でないため、翻訳不能として弾く。`IsColumn` が `[NavigationReference]` 付きプロパティを検出して `NotSupportedException` を投げる（外部キー列で絞るよう案内）。ラムダ引数直下のプロパティ参照だけで列判定すると、`Where(x => x.Customer == null)` が存在しない列 `[Customer] IS NULL` の SQL になり、実行時 DB エラーになる。属性判定は ConcurrentDictionary でキャッシュする。
  - インメモリも同じく断る（`src/QuickER.Runtime.InMemory/CLAUDE.md`「ナビゲーションを断る」）。EF Core は独自の結合へ翻訳するので断らない。
- 文字列一致（Contains / StartsWith / EndsWith）の null 引数は、全バックエンドで `ArgumentNullException` にする（`SqlQuery.Where` の共有ガードで fail-fast 統一）。ガードは C# が評価する位置だけを見る：`&&` / `||` の左が畳めれば（`QueryValueEvaluator.TryFoldCondition`。翻訳器の `TryFold` と同じ関数）左は見ず、C# が右を評価するときだけ右を見る。条件演算子 `test ? a : b` は test が畳めれば C# が評価する枝だけを、畳めなければ両方の枝を見る（QuickER 版の翻訳器は条件演算子を断るので、効くのは EF Core 版とインメモリ）。左の項が列を読んで畳めず右の項で決まるとき（`x.Name != null && v != null && x.Name.Contains(v)` の左結合）は、C# が先に評価する左の項を見てから右で畳み、test が右の項で決まるときも test の左の項を見る（右で決まる形を左を飛ばしてよい形と取り違えると、C# が投げる式で投げない）。外すと `filter == null || x.Name.Contains(filter)` が `filter` が null のとき C# は何も絞らないのに投げる（6S2T5）。自由な引数の判定（`QueryValueEvaluator.ReferencesFreeParameter`）も翻訳器と共有する。ガード：`table:StringMatchGuard`（C# の評価との突き合わせ。右の項で決まる形は行 `contains-column-left-associative-and-null`・`contains-column-left-associative-or-null`・`contains-right-folds-left-still-evaluated-null`・`contains-conditional-right-folds-test-still-evaluated-null`）・`table:TranslatorParityPredicates`（札 m6-string-match-guard の行）。
- 手書き LINQ の翻訳器はド・モルガン展開しないまま（docs の既知の割り切り）。
- 方言固有の部分（空・空白の判定、日付部品、固定長の `EndsWith`）は `src/QuickER.Runtime.SqlServer/CLAUDE.md`「式の翻訳（SQL Server）」・`src/QuickER.Runtime.Sqlite/CLAUDE.md`「式の翻訳（SQLite）」。
- ガード：`TranslatorParity{AdoSqlServer,AdoSqlite,InMemory}RuntimeTests`（期待値は同じ実装先から読み戻した全行へ C# のラムダを当てた結果。「ナビゲーションを使う条件・並び替えは NotSupportedException で断る」を含む）とその述語の表 `TranslatorParityPredicateRows`（値の側が null の `==` / `!=`・列側の `!=`・列どうし・否定の反転と深さ 1〜4・IN / NOT IN の null の要素と空・bool 列の短縮形・NULL 許容の decimal の行）、値オブジェクトの列の IN / null 変数は `BackendParityRuntimeTests`（シナリオ `query-null-comparison-and-ordering`）と `BackendParitySqlServerRuntimeTests`（ケース `value-object-in-null-semantics`・`value-object-in-all-null-elements`）、SQL の断片でしか言えない表明（パラメータの `ColumnName`・IN の null の要素をパラメータにしない数・等値以外の否定を `NOT (...)` で包む形）は `SqlExpressionTranslatorInClauseTests`・`SqlExpressionTranslatorNullComparisonTests`、`SqlExpressionTranslatorFoldingTests`・`table:TranslatorParityPredicates`（行 `comparer-*`・`contains-receiver-*`・`vo-*`・`equals-method-*`・`time-out-of-day-equals-method`）。変換と日付部品の IN は値の束縛の生成の表 `GeneratedRuntime/TranslatorParityBindings`（列の側と値の側の値を変える明示の変換・日付部品 × リスト・配列の水準と、台帳の項目 xt4 の証拠）と、単体の表の台帳の翻訳器の変換の表 `table:TranslatorConversions`（`SqlExpressionTranslatorConversionTests`。変換の種類ごとの SQL・束縛した値・断る例外・式木のコンパイルの回数と、日付部品の IN の形と列名の無い値の束縛の型。行の説明は守る腕。SQL Server の翻訳器をコンテナなしで見る）。mutation 実証済み。

## 識別子の引用（生成ランタイム）

- 生成ランタイムの識別子の引用は `EntitySaveMetadata.QuoteIdentifier` / `QuoteTableName`（テンプレート `_06` に在る。`internal` なので公開 API 面は変わらない）
  - テーブル名は最初の `.` で分割して引用する。DDL 側と揃える（まとめて引用すると、dbo 以外のスキーマの図で全 CRUD が実行時エラーになる）。分け方の写しの一致は `src/QuickER.Dialects/CLAUDE.md`「スキーマ修飾名の分け方（SchemaQualifiedName）」を見る
  - 列名は終端の引用文字を二重化する。`SqlExpressionTranslator.RawColumnName` は二重化を解いて返す（解かないと `[SqlColumnType]` の逆引きが外れ、型付きパラメータが黙って落ちる）
- `QuoteIdentifier` の emit ガードは `repositories`。EF Core 単独のスコープでは出さず、`ColumnList` は引用なしの列名にする
  - EF Core は自分で SQL を組むので、`ColumnList` は例外文の表記にしか使わない。ある方言の引用符で囲むと、ほかの方言で列名を取り違えて見せる
- SQL Server の FOR JSON（`JsonQueryPlanner`）も同じヘルパーを通す（列名・列の別名〔プロパティ名〕・Include の別名〔ナビゲーション名〕・相関の列名）
  - 素のまま書くと、`group` の列を持つ表の `Query()` や `Include(x => x.Order)` が構文エラーになり、`]` を含む列名で文が壊れる。FOR JSON PATH は角括弧を外した別名をキーにするので、JSON の形は変わらない
- ガード：`GeneratedIdentifierQuotingTests`（ランタイムパッケージを実行して引用を見る）・`EfCoreEntitySaveMetadataTests.ColumnList_IsUnquoted`・`TranslatorParityAdoSqlServerRuntimeTests` の予約語の 2 件・`CrudParityAdoSqlServerPlainQueryRuntimeTests`（`group`・`x]y` の列の値の比較）。mutation 実証済み

## 生 SQL バインダ

- 生 SQL の束縛は `RawSqlMapper.BindParameters` の 1 つだけで、QuickER 版の実行器（SQL Server・SQLite）・Save フックの文脈の `ExecuteSqlAsync`・EF Core 版の生 SQL が通す（方言の実行器に写しを置かない）。写しを置くと、展開の規則と SQL Server の型の規則が実行器ごとに割れる。
- コレクション値は `@名0,@名1,...` へ IN 展開する。置換は SQL の中のパラメータのトークン（`@` と、どの文字体系の文字・結合文字・数字・連結の記号・`$`・`#` が続くもの。前に識別子の文字か `@` があればトークンでない＝`ParameterToken`）を 1 回だけ走査し、名前が序数で一致するトークンだけを置き換え、書き込んだ文字は読み直さない。
  - 右の境界が無いと `@名Min` を、左の境界が無いと `@@ROWCOUNT` のようなシステム変数の末尾を置換して SQL が壊れる。境界を ASCII に限ると、`@状態名` のように非 ASCII の文字が続く名前の先頭を置換して壊れる。
  - 展開の名前は、プロパティ名・SQL に書いたトークン（`DECLARE @名0` の変数）・先に決めたほかの展開の名前のどれとも重ならない前置き（`名`・`名_`・`名__`…・大文字小文字を区別せずに比べる＝`ExpansionPrefix`）で作る。重ねると、兄弟のコレクション `@名1` の展開・同じ名前のスカラー・SQL の変数を展開が上書きするか、同じ名前のパラメータが 2 つになる（11 要素以上で `@名10` が別の展開とぶつかる）。
  - ガード：`table:NamedQueryRawSql`（行 `raw-sql-in-expansion-keeps-prefixed-names-and-system-variables`・`raw-sql-in-expansion-keeps-sibling-expansion-names`・`raw-sql-in-expansion-with-non-ascii-name`・`raw-sql-in-expansion-scalar-shares-expansion-name`・`raw-sql-in-expansion-avoids-sql-local-variable`）。境界の行は SQL Server の生成物だけが持つクエリ `GetByIdsBoundaryRaw`（`UniquenessSqlServerFixture`・`... IN (@rowcount) AND [order_id] >= @rowcountMin AND @@rowcount >= 0 ...`）を実 SQL Server で流し、左右どちらの境界を外しても SQL Server が SQL を断ってその行だけが赤になる。前置きの回避を外すと兄弟とスカラーの行、境界を ASCII に戻すと非 ASCII の行、SQL のトークンを予約から外すと SQL の変数の行が赤（mutation 実証済み）。
- SQL Server の値の型は `src/QuickER.Runtime.SqlServer/CLAUDE.md`「SqlParameter の明示型」の生 SQL の項。
- テキスト置換なので、文字列リテラル / コメント内の同名も置換される（docs に明記）。
- 空リストは `(NULL)` 展開で、`IN` は不一致（正）、`NOT IN` は全行 UNKNOWN で「全件除外」になる。空なら SQL を分岐する（docs に明記）。
- 生成前の静的検証（`RawSqlAnalyzer`）は生成器側の規則。

## 無制限バイナリ列の除外

利用者向けの意味論は `docs/code-generation-columns.md`（.ja）の「無制限バイナリ列の除外」節。
`ExcludeUnboundedBinaryColumns`（CLI `--exclude-unbounded-binary-columns`・GUI チェック）は、`varbinary(max)` / `image` / 長さ宣言なし BLOB / `bytea` 等の無制限バイナリ列を、QuickER 版 Repository の SELECT / UPDATE 対象から外す。

### 判定と列集合

- 判定は宣言ベースで、プロバイダの型マッパー（`CSharpTypeInfo.IsUnboundedBinary`）が行う。`varbinary(max)` / `image` / 長さなし BLOB は真、`rowversion` / `timestamp` / `binary(n)` / `varbinary(n)` は偽。
- 生成 Entity のプロパティへマーカー属性 `[UnboundedBinaryColumn]` を刻み、除外列一覧は Info 診断で通知する。
- ランタイム（`EntitySaveMetadata`）は属性をリフレクションで読み、列集合を分割する。
  - INSERT / BulkInsert は全列（初回書き込みで blob を渡せる）。
  - SELECT は縮小列（除外列は未取得状態＝nullable は null・非 nullable は空配列）。
  - UPDATE は縮小列（除外列に触れず既存 blob を温存）。
- 除外列に「null でも空でもない」値を残したまま UPDATE / SaveAsync（グラフカスケード）/ InMemory 更新 / リモートクライアント送信を試みると `InvalidOperationException`。サイレントなデータ取りこぼしを防ぐ。除外列の更新は生 SQL `ExecuteSqlAsync` へ誘導する。
  - 守りが見るのは保存が更新する行だけで、削除する行の下の Updated の子（保存は更新しない）は見ない。リモートのクライアントの送信前の守り（`GuardUnboundedBinaryOnSave`）も同じに Removed の行で止まる。見ると、直結が通す保存をリモートだけが断る。ガード：`BackendParityRuntimeTests` のシナリオ `blob-guard-skips-updated-child-under-removed-parent`・`blob-guard-skips-updated-child-under-removed-parent-without-cascade-delete`（更新する行そのものの守りは `blob-excluded-columns-read-and-write-guard`）。mutation 実証済み（Removed で止めないと 2 行がリモートの 2 実装先で赤・Updated の行も見ないと `blob-excluded-columns-read-and-write-guard` が赤）。

### EditModel / Mapper

- EditModel / Mapper は除外列へ rowversion とほぼ同じ規則を適用する。
  - 常時必須にはしない（`IsRequired` へ `IsExcludedUnboundedBinary`〔オプションとの AND 済みフラグ。正本は BuildEditModelProperty / BuildValueObjectEditModelProperty〕を AND）。
  - Mapper の `ApplyToEntity` は、入力が非 null のときだけ代入する（未入力は初期化子のまま＝未取得状態を維持し、`IsUnset` ガードを素通りして UPDATE が既存 blob を温存）。
  - さもないと、VO 有効 × NOT NULL 除外列（初期化子 `= null!`）で「通常フェッチ→通常列だけ編集→保存」が必須エラーと `?? throw` の 2 段で必ず落ちる。
  - 帰結：Mapper 経由では NULL 許容除外列を NULL へ戻せない（生 SQL / `Write{列}Async(null)` へ誘導）。
- NOT NULL の除外列は新規行（RowState=Added）でのみ必須にする（`IsRequiredWhenAdded`＝列テーブルの独立フラグ）。
  - VO×NOT NULL では null の INSERT は DB の NOT NULL 違反で必ず落ちる。正当な 2 段方式（INSERT→Write）は空の値（VO は `Create([])`・非 VO は空配列＝初期値で自然成立）を入れる形でしか成立しないので、この検証は DB 行き確定の null だけを列名つきで止め、正当な経路を塞がない。
  - 判定は基底 ValidateSelf ループの `IsRequired || (IsRequiredWhenAdded && RowState==Added)`。Added を抜けた行の必須エラーは else 枝の `ClearRequiredError` が取り下げる。
  - ガード：`CodegenCaseTests` の行 `exec-excluded-binary-required-when-added-*`、`BinaryColumnEditModelAdoSqliteRuntimeTests`（2 段方式の実測）。
- WithUnboundedBinary 取得後の Mapper 経由保存が UPDATE ガードで拒否されるのは設計どおり。組合せは `BinaryVoFixture` ＋ `BinaryColumnEditModelAdoSqliteRuntimeTests` が固定する。

### 取得・実装先ごとの扱い

- 生 SQL のエンティティ取得は縮小列が必須だが、SELECT に除外列を含めれば opportunistic にマップされる。名前付きクエリの DSL 射影が除外列を参照していれば、サーバー側刈り込み SELECT に含まれ値が取れる（WHERE 参照も可）。
- EF Core（DbSet 経由）は非適用（EF Core の列選択は EF Core の責務なので全列読み書き）。
- InMemory は読み取り・更新・射影で同じに動く：読み取り複製の除外列 strip・更新ガード・射影は完全クローンから。更新は除外列の blob を温存する（`src/QuickER.Runtime.InMemory/CLAUDE.md`「無制限バイナリ列（インメモリ）」）。
  - NOT NULL は検査しない（docs のインメモリの節「実 DB との既知の乖離」）。NOT NULL の除外列への Stream の `Write{列}Async(id, null)` と、NOT NULL の列が null の行の挿入・グラフ保存は、DB が断るのにインメモリは保存する。実装先の一致はこれを受け入れた手の差（NOT NULL の列への null の書き込み）として、インメモリだけをその手から後の比較から外す。ガード：`GeneratedRuntime/Parity`（行 `not-null-stream-set-null-excluded-blob-is-refused`・`not-null-insert-null-thumb-is-refused`・`not-null-insert-null-amount-is-refused`）。
- 読み取りオプトイン `SqlQuery<T>.WithUnboundedBinary()`（`SqlQueryPlan` の bool フラグ。API は常時生成・除外列なしは no-op）で、呼び出しごとに blob 込みで取得できる。
  - ON かつ Include なしのとき、SQL Server も SQLite も全列プレーン SELECT。OFF の Include なしの取得も縮小列のプレーン SELECT。SQL Server で FOR JSON を通るのは Include のある取得だけ。
  - InMemory は strip なしの完全クローンを返す（RowState=Unchanged の正当なエンティティ）。EF Core は元々全列のため no-op。
  - Include との併用は終端で `InvalidOperationException`（両順序を BuildPlan で検出）。
  - 効果はエンティティ形の取得（ToListAsync / FirstOrDefaultAsync）と射影のフォールバック経路（列抽出不能なセレクタ）。件数・存在確認・刈り込みが成立する射影には影響しない。取得後の除外列更新は既存 UPDATE ガードで throw する（生 SQL へ誘導）。
- VO・マルチターゲット・EF Core・InMemory・リモートと直交する。双方向同期とも併用可（行の転送からは外れ、`SyncOptions.IncludeUnboundedBinary` のときだけ列単位でコピーされる。`src/QuickER.Runtime.Sync/CLAUDE.md`「無制限バイナリ列」）。

### Stream アクセサ

- 除外列ごとにストリーミング Stream アクセサ `Read/Write{Column}Async`（＋ファイル糖衣 `Read/Write{Column}ToFile/FromFileAsync`）を追加生成する（`GenerateRepositories && ExcludeUnboundedBinaryColumns` かつ除外列があるときのみ）。O(チャンク) で、blob 全量をメモリに載せない唯一の手段。
- 契約の挿入先はリモート契約の有無で変わる。OFF なら全機能面 `I{Entity}Repository`。ON（GenerateRemoteContracts / Services）ならリモート面 `I{Entity}RemoteRepository` へ移設する（全機能面はリモート面を継承するので純粋に追加的。ファイル糖衣の `this` 対象も追従）。ランタイム共通の基底 `IRemoteRepositoryCore` には載せない（エンティティ固有のため per-entity 面のみ）。
- 契約・薄い委譲実装（QuickER 2 方言＋InMemory は固定 infra のエンジンへ委譲。列名は `EntitySaveMetadata` 経由で焼き込まない）・EF Core 版 Repository は `NotSupportedException`・ファイル糖衣は拡張メソッド静的クラス（Stream 版へ 1 行委譲）を `CSharpGenerationModelBuilder.BinaryStream.cs` が整形済みブロックとして組み立てる。
- エンジンの細部は `src/QuickER.Runtime.SqlServer/CLAUDE.md`「無制限バイナリ列のストリーミング」と `src/QuickER.Runtime.Sqlite/CLAUDE.md`「無制限バイナリ列のストリーミング」。
- `CanSeek` でない Stream は `length` 必須（方言中立に統一。欠落は `ArgumentException`）。
- Stream はちょうど `length` バイトを返さなければならない。`UnboundedBinaryColumns.ResolveWriteLength` がシーク可能な Stream の残りと違う明示の `length` を断り、エンジンは Stream を `UnboundedBinaryColumns.WithExactLength` 越しに読む（SQL Server は SqlParameter へ渡す値・SQLite は blob へのコピー元・インメモリは MemoryStream へのコピー元）。外すと、SQL Server は `length` を無視して Stream の中身をすべて保存し、SQLite は先に確保した zeroblob の残りを 0 で埋めたまま true でコミットする（どちらも例外にならない）。
- `source=null` で SET NULL、行なし / NULL は false。INSERT 専用メソッドはなく「INSERT→Write の 2 段」。楽観排他はスコープ外。
- 列を名前で受ける書き込み（Save フックの After の `WriteBinaryColumnAsync`＝QuickER 版の 2 方言とインメモリ、インメモリの Stream アクセサの土台）は、列を `EntitySaveMetadata.ExcludedColumnByPropertyName` の 1 か所で引き、除外した無制限バイナリ列でない列と知らない列を `ArgumentException` で断る。除外していない列へ書くと、保存の UPDATE が書く列を生の文で書き換え、インメモリは版を進めずに値を変える。同期のエンジンの行を読み書きする口（`SqliteLocalRowStore` の `ReadBinaryLengthAsync`・`ReadBinaryAsync`・`WriteBinaryAsync`）も同じ 1 か所で引く。除外列を出さない構成のその口のスタブ（`EntitySaveMetadata` の引き方を持たない）は、同じ断りの文を写した `ArgumentException` を返す（文を共有するための公開の工場は足さない）。
- リモート時の HTTP でのストリーミング転送は `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「バイナリ転送エンドポイント」。
- ガード：`BinaryColumn{AdoSqlite,EfCoreSqlite,RemoteAdoSqlite}RuntimeTests`・`BinaryColumnInMemoryRuntimeTests`（WithUnboundedBinary の取得・Include 併用例外・取得後 Update ガード・Stream の往復 / SET NULL / 行なし / 非シーク length 必須 / ファイル糖衣）、`BinaryColumnAdoSqlServerRuntimeTests`、実装先の一致のシナリオ `blob-stream-contract`（QuickER 版〔SQLite〕・インメモリ・リモート）、`BinaryColumnRemoteAdoSqliteLengthRuntimeTests`。列の断りは実装先の一致のシナリオ `hook-after-write-binary-to-non-excluded-column-is-refused`・`hook-after-write-binary-to-unknown-column-is-refused`。mutation 実証済み（QuickER 版のエンジンとインメモリのフックの context の引き方を 1 つずつ断らない引き方に戻すと、どちらも 2 シナリオが赤）。インメモリの Stream の土台（リポジトリの protected の `WriteUnboundedBinaryColumnAsync`）は、生成の Stream アクセサが除外列の名前（`nameof`）だけを渡すので公開の口からは届かず、実装先の一致のシナリオ `blob-protected-write-by-property-name-refuses-non-excluded-column`（手書きの部分クラスの `IOrderBinaryColumnByNameWriter` が protected を直接呼ぶ。QuickER 版〔SQLite〕とインメモリ）が守る（引き方を戻すとこのシナリオだけが赤）。

## パッケージの依存集合と公開 API 面

- ランタイムパッケージ 7 csproj の依存集合は完全一致で固定する。
  - Core：PackageReference ゼロ。
  - SqlServer：Microsoft.Data.SqlClient のみ。
  - Sqlite：Microsoft.Data.Sqlite＋SQLitePCLRaw ピンのみ。
  - EntityFrameworkCore：Microsoft.EntityFrameworkCore.Relational のみ。
  - InMemory：PackageReference ゼロ（Core への ProjectReference のみ）。
  - Sync：PackageReference ゼロ（Core への ProjectReference のみ）。
  - AspNetCore：PackageReference ゼロ＋FrameworkReference は `Microsoft.AspNetCore.App` の 1 つだけ（他 6 つは FrameworkReference を持たない逆表明も固定。共有フレームワーク参照は参照側プロジェクトの種別を縛るため）。
  - DI 系・ADO・他方言を足すとガードが落ちる。依存を足す前に「それは本当にパッケージの責務か（スキーマ依存物ではないか）」を疑う。
  - ガード：`RuntimePackageProjectDependencyGuardTests`。
- ランタイムパッケージ 7 種の公開 API 面はスナップショットで固定する（`tests/QuickER.Tests/PublicApi/{アセンブリ名}.approved.txt`）。
  - リフレクションで型・基底 / 実装インターフェイス・public / protected メンバーのシグネチャ・省略可能引数の既定値・定数値・列挙体の値を正規化した CRLF テキスト。属性・XmlDoc・NULL 許容注釈・コンパイラ生成物は対象外。正規化仕様の正本は `PublicApiSnapshot` の XmlDoc。
  - ロックステップ版で「同一メジャー内は互換」を SemVer で宣言している以上、メンバーの削除・シグネチャ変更は利用者のコンパイル済みコードを黙って壊す。依存集合・型集合（`CodegenCaseTests` の行 `code-split-runtime-files-hold-no-schema-dependent-types`）に加えて面そのものを固定する。
  - 承認ファイルの更新は既存フィクスチャと同じ 1 コマンド（`QUICKER_REGEN_FIXTURES=1` ＋ `--filter "FullyQualifiedName~Drift"`）。再生成は承認であって検証ではない。差分が出たら先に「利用者を壊す変更か」を判断する。
  - スナップショットはコンパイル済みアセンブリを読むため、テンプレート変更がパッケージの公開 API 面を変えるときは「regen → 再ビルド → regen」の 2 回が要る。1 回目は旧アセンブリの面で承認してしまい、環境変数なしの検証実行でスナップショットだけが赤になるのが正常な合図。2 回目の承認前に差分の目視判断を飛ばさない。

## トランザクション失敗経路

- 生成 Repository のトランザクション失敗経路は、catch から共有ヘルパー `SqlTransactions.RollbackQuietlyAsync` だけを呼ぶ（Save 単一 / 複数・SQLite の BulkInsert / blob write・ExecuteDelete・複数の文を流す `ExecuteSqlBatchAsync` の 6 箇所）。コミット後処理（`versions.Apply()` / `AcceptChanges`）は try の外に置く。
- ヘルパーは「完了済み（`Connection is null`）なら何もしない・Rollback 自身の例外は握り潰す・常に `CancellationToken.None`」。完了済みトランザクションへの Rollback は `InvalidOperationException` になり、catch から出た例外が伝播中の元の例外を置き換えて、失敗原因が完全に消える（ビルドでも型検査でも出ない）。
- トランザクションの破棄も失敗経路の一部で、生成テンプレートはトランザクションを `using`（`await using var`・`using var`・`using (var`・`await using (var` のどの書き方も）で受けず、`try` の `finally` から `SqlTransactions.DisposeQuietlyAsync` を呼ぶ。対象は QuickER 版の Save 単一 / 複数・BulkInsert・`ExecuteSqlBatchAsync`・SQLite の blob の読み取り（自分で張ったトランザクションだけ）と書き込み・カスケードの ExecuteDelete と、EF Core 版の ExecuteDelete・`UpdateWritingOwnColumnsAsync`・`SaveTrackedGraphAsync` の 10 か所。
  - 終わっていないトランザクションの破棄は巻き戻しを流す。網が切った接続では、catch の `RollbackQuietlyAsync` が巻き戻しの失敗を握った後もトランザクションが終わらずに残り、破棄の巻き戻しが投げる（SqlClient は `SqlTransaction.Dispose` → 「接続は閉じています」の `InvalidOperationException`。EF Core の `IDbContextTransaction` も同じ所を通る）。`finally` から出た例外は伝播中の元の例外（網の `SqlException`・フックの例外）を置き換え、利用者に網の失敗が見えず `RemoteConnectivity.IsUnreachable` も偽になる。
  - 成功の経路では COMMIT が済んでいて破棄に巻き戻すものが無いので、破棄の例外を捨てても結果は変わらない（XmlDoc に書く）。
  - EF Core 版の競合の catch の中の巻き戻し（試行をやり直す前）は、`EfCoreWriteOutcome.RollbackQuietlyAsync`（`IDbContextTransaction` の `RollbackAsync` を `CancellationToken.None` で流し、失敗を握る）を通す。巻き戻しの例外が本当の失敗になると届かない判定が偽になる。静かにすれば、次の試行が切れた接続でドライバの網の例外を受け、分類器がそれを判定する。
  - 同期（`_10`）は SQL の `BEGIN` で張り、トランザクションのオブジェクトを持たないので対象外。
  - 本物のドライバで破棄の例外が元の例外を置き換えるのは、SqlClient が網の失敗に気づいてトランザクションを終わらせる前の、ドライバの中の競争の窓だけで、決定的に作れない（生成のコードは `SqlTransaction`・`SqliteTransaction` へキャストするので偽の接続でも作れない）。欠陥の形は「呼ぶ場所が `using` に戻る」と「関数が例外を握らなくなる」の 2 つなので、守りは規則と関数の行の 2 つにする。
- ガード：`SqlTransactionRollbackTests`（実 SQLite の挙動と生成コードの構造・`DisposeQuietlyAsync` が破棄で投げる偽のトランザクションの例外を外へ出さず、投げない破棄をちょうど 1 回呼ぶ）・`SourceRuleTests`（規則 `template-transaction-using`＝テンプレートのトランザクションの `using` の 4 つの書き方と `SqlTransactions` の外の `DisposeAsync` を断る・拾う綴りと拾わない綴りの自己検査つき）。mutation 実証済み（関数の catch を外すと関数の行が赤・呼ぶ場所を 4 つの書き方のどれで `using` に戻しても規則が赤）。
- 振る舞いの行：`ConnectivityAdoSqlServerStatementRuntimeTests`（H2 の行。Id は組み立てた名前 sql-client-ado-save-hook-context-hook-throw。Save フックが中継をリセットしてから投げた例外が、巻き戻しと破棄を経てもそのまま呼び出し側へ届く）・`table:DatabaseStatement`。

## 届かない失敗と結果の分からない書き込み

- 失敗が答えを得られなかったかの分類は `RemoteFailures.Classify`（Core・`_06`）の 1 つで、届かない判定 `RemoteConnectivity.IsUnreachable`・リモートの包み・直結の包み・サーバーの 503（`src/QuickER.Runtime.AspNetCore/CLAUDE.md`「DB を使えない失敗の 503」）が同じ分類を読む。写しを作ると、判定と包みと 503 が同じ失敗に違う答えを出す。
  - DB の例外（`DbException`）は、`DbException` が続く間だけ連鎖を辿り、網の層の例外（`Win32Exception`＝`SocketException` の基底・`IOException`・ドライバの `TimeoutException`）か、番号だけで接続の失敗を報告するドライバのエラー番号（MySQL 1042・Oracle 12545 / 50000 / 12170 / 12541 / 50232。`DatabaseConnectionErrors`）を見つけたら届かない、ほかの例外で止まれば答えた失敗（制約違反・セッションの切断）とする。番号はドライバの型を参照せずリフレクションで読む（Core はドライバに依存しない。トリミングで削られると答えた失敗に倒れる＝docs の既知の割り切り）。確かめたドライバは SqlClient・Npgsql・MySql.Data・MySqlConnector・ODP.NET。
  - 呼び出し元自身の取り消し・DB が答えたエラー（制約違反など）・包みそのものは答えた失敗で、判定は偽。
- **直結の包み**：答えが失われた書き込みを DB がコミットしているかもしれない所だけを `WriteOutcomeUnknownException` に包む。SQL Server の QuickER 版（`DirectWriteOutcome`・`_04`）と、どのプロバイダの EF Core 版（`EfCoreWriteOutcome`・`_08`）。
  - 包むのは、自動コミットの文か、その呼び出し自身のトランザクションの COMMIT の、判定が真の失敗だけ。接続を開く間の失敗（何も送っていない）・COMMIT の前のトランザクションの中の失敗（巻き戻る）・外のトランザクションに加わる呼び出し（Save フックの文脈・接続が開くときに参加した `TransactionScope`。結果は外が決める）は包まない。
  - EF Core 版は、接続を開いた後に送ったと記録し（再試行の戦略の試行をまたいで保つ）、接続を対で開き閉じするので、呼び出し元が開いた接続は開いたまま残す。
  - SQLite とインメモリはプロセスの中で動き、失敗はライブラリの答えなので包まない（SQLite は SQL Server と同じ呼び口を通り、何もしない）。
  - 包みすぎると読み直しの要らない失敗で利用者に読み直しを強い、包み漏らすとコミットしたかもしれない書き込みをそのまま再試行させて 2 回書く。
- 双方向同期は包みを外して内側の失敗を報告する（`src/QuickER.Runtime.Sync/CLAUDE.md`「送信」）。
- ガード：`table:DatabaseStatement`（DB に届いた後の失敗＝ロック待ちのタイムアウト・中継のリセット・セッションの切断・トリガーの中の切断・COMMIT の切断・外のトランザクション・Save フックの文脈・利用者が開いた接続 × 5 つのドライバ）・`table:DatabaseConnectivity`（接続の段の失敗 × ドライバ × 操作）・`table:ConnectivityFailure`（組み立てた例外の判定）・`SqlTransactionRollbackTests`。

## グラフ保存

### 書く順

- グラフ保存の書く順は `GraphSaveOrder`（Core）の規則 1 つで、Save フックは 4 つの実装先が同じ順に走る。文の順は QuickER 版とインメモリがこの順で、EF Core は SaveChanges が決める（EF Core の補いは `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「書く順への対応」）。
  - 手放す行を先に：同じ保存で、新しい行か更新する行（取る行・insertWhenUpdateMissing の挿入になる行を含む）の今の一意な値（主キーを除く `[UniqueConstraint]`＝代替キーを含む）が、更新する行（手放す行）の保存先の値と同じで、手放す行の今の値と違うなら、取る行を手放す行の歩きの後へ移す（`GraphSaveOrder` の `OrderByReleases`。①の段の中と③の段の中だけで並べ替え、段をまたぐ組は移さない）。鎖はどの段も移し、互いに取り合う循環の組は移さない（DB が最初の更新で断る＝ほかの形と同じ）。取る行が手放す行の祖先なら、取る行を動かさず、手放す行へ下る道の子を取る行の前へ後回しにする（取る行が新しい行なら並べ替えない＝新しい行は下の行より先に挿入するので、QuickER 版は断る）。Save フックの順も手放す行が先になる（今の順で通る保存の順は変わらない＝移すのは取る行が手放す行より先に来る組だけ）。
  - 保存先の値は実装先ごとに読む（`GraphSaveOrder.StoredRowsToRead` が、同じ保存で 2 行以上を書く型の更新する行を名指し、`For` の引数 `storedRows` で受ける）：QuickER 版はトランザクションの中の `SelectByIdSql`（`ReadStoredRowsAsync`）、インメモリはストアの行、EF Core は試行ごとの追跡しない読み取り。書く順の規則は `GraphSaveOrder` の 1 か所のままで、読み方だけが実装先ごと。外すと、取る行を先に渡した保存が QuickER 版で DB に断られ、EF Core と結果が割れる（フックの順も手放す行が先になる）。
  - ガード：`GraphSaveOrderTests.Releases_WriteTheTakingRowAfterTheGivingRow`（行 `release-*`）・`StoredRowsToRead_ListsUpdatedRowsOfSharedTypesOnly`、`GeneratedRuntime/Parity`（乱数の列の手 `TakeReleasedName` が別の乱数の列で取る行の順を混ぜ、形の印 `TakesReleasedNameEarly` を次元表が必須の組として数える）・`BackendParityRuntimeTests` のシナリオ `graph-updated-rows-take-unique-values-released-taker-first`・`graph-updated-root-takes-unique-value-released-by-referral`・`graph-updated-referral-takes-unique-value-released-by-later-referral`・`graph-held-back-referral-takes-unique-value-released-by-later-referral`・`graph-new-row-takes-unique-value-released-by-later-update`、`BackendParitySqlServerRuntimeTests` のケース `alternate-key-new-takes-released-*`・`alternate-key-gone-insert-takes-released-*`（新しい行・insertWhenUpdateMissing の挿入が代替キーを取る形）。
  - 行を削除しない保存はグラフの順（各ルートをたどり、新しい行と更新する行は子より先）。
  - 行を削除する保存は 3 段：①削除しない書き込みをグラフの順に（削除する行と後回しの行は、その下の行ごと飛ばす）②削除をたどった順に（サブツリーは子から）③後回しの行を、その下の行と一緒にたどった順に。
  - `GraphSaveOrder.For` が根を 1 回たどって `StartingPoints`（削除も後回しもしない根 → `Deletions` → `HeldBack`）を作る。歩く側はその始点から順に歩き、子のループで `Defers(child)` の子を飛ばす（後回しの行の下の削除も 2 段目へ回し、3 段目の歩きでは飛ばす。後回しの行の下の行は個別には後回しにしない）。
- 後回しにするのは、同じ保存で削除する行がまだ持つ値を取る行だけ。
  - 削除する行の主キーか一意な値（`[Key]` と `[UniqueConstraint]`）を取る新しい行と、一意な値（主キーを除く）を取る更新する行。
  - 新しい行の未設定の外部キーは、整合の検査が埋める値（今の親のキー）で読む（`GraphSaveOrder.For` が `GraphConsistency.Check` を呼び、`TryGetFilledValue` を読む）。親のキーを親の Before のフックが決める形は、計画の時点で親のキーが未設定なので null を含む値として何にも重ならない（docs の制限）。行のキーは全部の `[Key]` の組で比べる（複合主キーの子に届くのは EF Core だけ）。外すと、外部キーを含む一意制約の値を取る新しい子を後回しにせず、DB に断られる。ガード：`GraphSaveOrderTests` の `HoldBack_ReadsUnsetForeignKeyFromParent`（行 `hold-back-unfilled-fk-*`）・`HoldBack_ComparesTheWholeKey`（行 `composite-key-hold-back-*`）。実装先どうしの一致は `BackendParityNotGenerated` の Pending（BackendParity の世界に外部キーを含む一意制約の子と複合主キーの表が無い）。
  - 値は削除する行と、削除が連鎖するときはその下の既存の行から集める（新しい行の値は集めない）。`IncludeKeys.Normalize` の形で、文字列は大文字小文字を区別せずに比べ、null を含む値は何にも重ならない。`[UniqueConstraint]` は属性型を出す構成でだけ読む。
- 削除を後ろへ回すので、子を別の親へ移して元の親を消す保存が根の並びに依らず通る。削除が先に走ると、外部キーに断られるか、CASCADE が移した行まで消して続く更新が偽の NotFound になる。
- 段の中はグラフの順なので、新しい行を参照する行はその後に書く。値が重なる新しい行を、それより前に書く行が参照する形は 1 回では通らない（docs の既知の制限＝3 回の保存に分ける）。2 行の一意な値の入れ替えも DB が最初の更新で断る（インメモリは通す）。逆に、代替キーを手放す行を参照する行を同じ保存で別の行へ向け直す形は、QuickER 版は向け直す行を先に渡せば通り、EF Core 版は渡す順に依らず外部キーに断られる（docs に書いた受け入れた差。`src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「変わった代替キーを自分で書く」）。
- キーも同じで、同じ保存で行を削除し同じキーの行を足すと置き換わる（DB に無いキーでは新しい行が残る）。EF Core は同じキーの削除と挿入を 1 つの UPDATE に畳むので、戻り値の行数だけが 1 になる（BackendParity の既知の違い）。
- 実装：QuickER 版は `EntityGraphSaver.SaveGraphsAsync`（Repository の単一・複数の入口が通る。既存の `SaveAsync` はグラフの順のまま）、インメモリは Before の走査と書き込みの走査が同じ計画を歩く。
- EF Core で 3 段に従うのは記録の順（＝フックの順）だけで、文の順は 1 回の SaveChanges の中で EF Core が決める。補いは `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「書く順への対応」「変わった代替キーを自分で書く」（試行ごとの外部キーの読み取りと、一意制約ごとの `HasIndex(…).IsUnique()`。削除する行の値を代替キーで取る行があるときは、3 段目を 2 つめの文脈の SaveChanges で書く。分ける判定は `GraphSaveOrder.TakesDeletedValue`＝後回しの判定の本体を列で絞ったもの）。
- ガード：`GraphSaveOrderTests`、`BackendParityRuntimeTests` のシナリオ（`graph-delete-then-add-same-unique-value-*`・`graph-remove-and-add-same-key-*`・`graph-move-*`・J3 の `graph-updated-row-takes-deleted-unique-value-*` と、子を持つ形の `graph-updated-row-takes-unique-value-of-deleted-row-with-children-*`、新しい行を後回しにしない `graph-new-row-referenced-by-another-root-*`・`graph-save-new-row-without-shared-value-keeps-order`、順序を固定する `graph-save-*-keeps-order` など）、`GraphSaveEfCoreSqlServerRuntimeTests`、`GraphSaveSqliteFileRuntimeTestsBase.NullUniqueValues_DoNotOrderTheSave`、`BackendParitySqlServerRuntimeTests`（`move-stale-note-and-delete-old-gadget`）、`ConcurrencyInMemoryRuntimeTests.SaveAsync_RemoveAndAddSameKeyInOneSave_KeepsNewRow`。mutation 実証済み。

### 削除した子の外れ方

- グラフ保存が成功したら、削除した子は残った親のカスケードのコレクションから外れる（4 つの実装先で同じ）。
  - 子の RowState は Removed のまま。Save フックが飛ばした子は残す。単一のカスケードの子（1 対 1）は外さない。削除したルートの子孫には触れない（`EditModelCollection` の `AcceptChanges` と同じ規則）。
  - 規則の本体は Core の `CascadeCollections.RemoveDeletedChildren` 1 つ。ADO の 2 方言・インメモリ・EF Core の `EntityGraphSaver.AcceptChanges` と、リモートのクライアントの `AcceptChanges` が呼ぶ。
- ガード：`BackendParityRuntimeTests` の `graph-remove-child-through-root`・`graph-remove-children-one-skipped-by-hook`・`graph-remove-root-with-children`、`BackendParitySqlServerRuntimeTests.DeletedSingleChild_StaysOnItsNavigation`。mutation 実証済み。
- 削除する行の下の新しい行（Added）には DELETE（インメモリはストアからの削除）を送らない（QuickER 版の `DeleteGraphAsync`・インメモリの `DeleteGraph`。EF Core はもとから登録しない）。Save フックの Before / After と記録は変えない。外すと、同じキーの別の行（別の親の下の新しい行・グラフの外の既存の行）を消すか、版のある表で偽の競合になる。外せないコレクションの削除する子は整合の検査が書く前に断るので、`RemoveDeletedChildren` には届かない。ガード：`BackendParityRuntimeTests` のシナリオ `graph-delete-added-under-removed-*`（フックの回数と順も比べる）・`BackendParitySqlServerRuntimeTests`（ケース `delete-added-note-under-removed-gadget`）。
- EF Core 側の補い（保存が渡したエンティティのナビゲーションを変えない・`ClientNoAction`・削除フックの順）は `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`「渡したエンティティのナビゲーションを変えない」「削除の振る舞いとフックの順」、リモートが飛ばした行を応答に載せる規則は `src/QuickER.Runtime.AspNetCore/CLAUDE.md`「保存の応答は列の値を運び位置で突き合わせる」。

### グラフ保存の外の子

- `[NavigationReference]` の `cascade` が偽の子方向（リレーションの印 `ExcludeFromGraphSave`。生成の側の正本は `src/QuickER.CodeGen.CSharp/CLAUDE.md`「グラフ保存が辿る子と論理の制約の印」）は、グラフ保存の書き込みと削除・`MarkAdded(includeChildren: true)`・カスケード削除の閉包のどれも辿らない（4 つの実装先で同じ）。
  - 親を保存しても、印の子は Added でも挿入せず、Updated でも書かず、Removed でも消さず、子の RowState も変えない。根の削除はその子を残す。
  - 名前付きクエリの Include は子として読む。リモートの応答は、印の子の除外列も運ばない（除外列の取り除きは印の子も歩く）。
  - 辿ると、利用者が保存の対象から外した子を親の保存が書き換え、根の削除が消す。
- 論理の外部キー・一意制約（DB に無い）は、どの実装先も強制しない（インメモリは論理の一意制約で断らない）。`CheckUniquenessAsync`・`CheckReferencesAsync` は数える。
- ガード：`BackendParityRuntimeTests` のシナリオ（`graph-save-excluded-children-are-not-written`・`graph-save-excluded-children-are-not-marked-by-mark-added`・`graph-save-excluded-children-are-kept-by-root-delete`・`graph-save-excluded-children-are-kept-by-execute-delete`・`graph-save-excluded-children-are-read-by-named-query-include`・`graph-save-excluded-children-blob-is-stripped-from-named-query-include`・`graph-save-excluded-logical-unique-is-accepted-and-reported`・`graph-save-excluded-logical-foreign-key-is-counted-by-reference-check`）。

### 整合の検査

- グラフ保存は、外部キーとナビゲーションが食い違うグラフと、同じ行を 2 回書くグラフを、書く前に 4 つの実装先で同じ規則で断る。規則の本体は Core の `GraphConsistency.Check` 1 つ。
  - 入口：QuickER 版の `EntityGraphSaver.SaveGraphsAsync`・インメモリの `SaveRootsAsync`・EF Core のグラフ保存（DbContext を作る前）・リモートのクライアントの `SaveAsync` の単一と複数（送る前＝サーバーまで届けて 500 にしない）。
  - たどるのは保存がたどる行だけ（削除する行は `cascadeDelete` のときだけ下へ、ほかは `cascadeSave` のときだけ下へ）。
- 外部キーとナビゲーションの食い違い：親が持つナビゲーション（単一・コレクション）の子の外部キーが親の主キーと違えば `InvalidOperationException` で断る（削除する子は見ない。変更の無い子も見る）。
  - 新しい子で外部キーが既定値のものだけは、断らずに親のキーで埋める（`Fill`）。埋めるのは子の Before のフックの直前なので、親の Before のフックが決めたキーが子へ届く（QuickER 版は `SaveNodeAsync` の挿入の枝・インメモリは Before の走査・EF Core は Before のループの挿入。フックが無ければ書く前にまとめて `FillAll`）。
  - 2 つめの別の親に持たれた新しい子は断る。
- 同じ行を 2 回書く：同じ (型, 正規化したキー) の行に複数のインスタンスで届くとき、書き込み（更新・新しい行）が 2 つ以上、削除が 2 つ以上、削除と更新の両方、のどれかなら断る。
  - 削除と新しい行の組（置き換え）は断らない（`GraphSaveOrder` の後回しが置き換えにする）。
  - どのインスタンスも変更を持たなければ、2 つめ以降を EF Core が追跡しない（`IsUntracked`。追跡すると同じキーの 2 つのインスタンスで EF Core が断る）。キーが未設定の行は数えない。
- 同じインスタンスに 2 つの道で届く：保存の 2 つのコレクションに持った同じインスタンスや、複数のルートの保存の一覧に 2 回渡した同じ根が、自分の変更（新しい行・更新・削除）を持てば、`Collect` が 2 度目に届いたところで断る（キーが未設定の新しい行も）。
  - 変更の無いインスタンスへの 2 度目は通す。ただし、2 つの道がどちらもインスタンスを削除するか、下に変更を持つ行（削除の道が消し、ほかの道が書くか、両方の道が書く）があれば同じく断る（`WrittenOnBothPaths`。道の順に依らない）。削除の道と保存の道で届き、下に変更の無い行だけなら、消すのは削除の道 1 回だけなので通す。変更の無いインスタンスに 2 度届く道はどちらも必ずその下を歩くので（子として届くのは親の道が子を歩くとき＝保存の道は `cascadeSave`・削除の道は `cascadeDelete`、根として届くのは `cascadeSave` で下に変更があるときだけ）、カスケードの指定は見ない。道ごとに下を歩き直すので、QuickER 版は下の新しい行を 2 回挿入して主キーで断られ、EF Core は 1 回書いて After のフックを道の数だけ鳴らしていた（3 回目の効果測定の HB8）。ガード：`BackendParityRuntimeTests` のシナリオ `n3-unchanged-instance-*`（道の数 2・3 × 単数の SaveAsync の紹介先のコレクション・複数形の SaveAsync の根 × 変更の位置＝子・孫・下に変更の無い対照）と `n3-unchanged-instance-{deleted-twice|deleted-then-saved|saved-then-deleted}-{none|unchanged|added}`（削除の道を含む組 × 下の行）。
  - 外すと、QuickER 版とインメモリは道ごとに書き（2 回の INSERT は主キーで断られ、2 回の UPDATE は 2 行と数える）、EF Core は 1 回だけ書き、リモートのクライアントは 2 回送ってサーバーに断られる。EF Core で同じ行を持つ 2 つのナビゲーションを Include して編集したグラフがこの形になる（docs のグラフ保存と EF Core モード・CHANGELOG の Breaking）。
  - ガード：`BackendParityRuntimeTests` のシナリオ `n3-same-instance-two-collections-new`・`-update`・`-delete`・`n3-same-instance-twice-in-roots`（5 実装先とも書く前に断り、フックは鳴らない）。mutation 実証済み。
- 残す行のカスケードのコレクションが削除の印の子を持ち、保存の後にその子を外せない（`ICollection<T>` でない・`IsReadOnly`＝配列・`ReadOnlyCollection<T>`。判定は `CascadeCollections.CanRemoveFrom`）なら、書く前に名指しの `InvalidOperationException` で断る（Save フックが飛ばす子も数える）。削除の道で 2 度目に届いた変更の無いインスタンスは削除する行に数え、`cascadeDelete` なら下を歩き直す（道の順に依らない）。同じ行・未設定のキー・名指しの文の行のキーは全部の `[Key]` の組（`CompositeKey`）。外すと、外せないコレクションは保存の後に例外になるか子を残して次の保存がもう一度消し、保存の道が先の並びでだけ同じキーの別のインスタンスの変更と組まずに通り、複合主キーの別々の行（EF Core だけが届く）を同じ行として断る。ガード：`BackendParityRuntimeTests` のシナリオ `graph-readonly-collection-*`・`n3-unchanged-instance-*-other-*`、`GraphSaveOrderTests.SameRows_CompareTheWholeKey`（行 `composite-key-same-rows-*`）。
- 外すと、実装先ごとに保存の結果が割れる（QuickER 版とインメモリはナビゲーションを無視して外部キーで書き、EF Core は fix-up でナビゲーションを採り、同じ行の 2 回の書き込みは後勝ちか追跡の衝突になる）。
- 乱数の列では食い違うグラフを作らない（どの実装先も断るので、後の列が何も比べなくなる）。
- ガード：`BackendParityRuntimeTests` のシナリオ `n2-navigation-overrides-foreign-key`・`n2-unchanged-child-foreign-key-differs`・`n2-parent-reference-differs`・`n2-new-children-take-parent-keys`・`n2-hook-assigned-keys-reach-new-children`・`n3-same-row-one-instance-changed`・`n3-same-row-both-instances-changed`、`RemoteSaveResponseClientTests.Save_InconsistentGraph_IsRejectedBeforeSending`・実装先の一致の `n2-*` / `n3-*`（`n3-unchanged-instance-*` を含む）。mutation 実証済み。

### AcceptSaved

- EditModel が保存を受け入れるのは Mapper の `AcceptSaved` で、保存の後の Entity の状態を 1 行ずつ見て決める。`editModel.AcceptChanges()` の意味は変えない（保存を見ずに全部を受け入れる）。
  - 生成 `ApplyToEntity` の最後の `RememberApplied` が、EditModel に自分から作った Entity を覚えさせる（Core の internal。読み込み〔`ApplyToEditModel`〕と受け入れで捨てる）。子は位置でなくこの対応でたどる（保存は削除した子をコレクションから外すので、位置ではたどれない）。
  - 覚えるのは保存用の組み立て（`includeRemoved: true`）だけで、表示用の組み立て（`false`）は記録を変えない（Mapper の `RememberApplied` の先頭の判定）。最後の保存用の組み立てが前の記録を置き換えるので、受け入れられるのは最後に組み立てたグラフだけ。表示用の組み立てが記録を置き換えると、保存したグラフの代わりに保存していない表示用の Entity（Added のまま）を見て、書いた行をフックが飛ばした行と取り違え、保存した変更が受け入れられずに残る。
  - ガード：`GeneratedRuntime/EditModelOps`（段 2 の手の表示用の組み立て → 受け入れ）。mutation 実証済み（判定を外すと赤）。
  - Mapper の `AcceptSaved(editModel, entity)` は、EditModel が覚えている最後の保存用の Entity と違う Entity（参照の比較）を受けたら、何も受け入れずに契約を名指しした `InvalidOperationException` を投げる（覚えていなければ渡された Entity で受け入れる）。子は記録でたどるので、2 回目の保存用の組み立ての後に 1 回目の Entity で受け入れると、根は 1 回目の結果・子は 2 回目の Entity（保存していない Added のまま）を見て、書いた行をフックが飛ばした行と取り違える。黙って受け入れるとその食い違いが残る。コレクションの `AcceptSaved` は要素ごとに記録で引くので、この検査を持たない。
  - ガード：`GeneratedRuntime/EditModelOps`（段 2 の手の保存用の組み立て → 受け入れ＝表明 6：投げて店は保存の結果のまま・HasGraphChanges と RemovedItems は受け入れる前のまま。続けて 2 回目の Entity〔保存していない〕で受け入れ直すと投げず、どの行も保存が飛ばした行の扱いで残る〔足して消した新しい行だけは去る〕）。mutation 実証済み（検査を外すと 8 群が赤・受け入れてから投げると 6 群が赤）。
  - Entity が Unchanged＝書いた行は、列を読み戻して（`LoadSavedColumns`＝既定は `LoadColumns`。子のコレクションは作り直さない）Unchanged にする。読み戻しを外すと、版が古いままで 2 回目の保存が偽の競合になり、Before フックが書いたキーも戻らない。
  - 組み立ての後・受け入れの前の変更（保存の間の編集・`MarkRemoved()`・`Remove()`）は、受け入れが残して次の保存が書く。
    - `RememberApplied` が確定値の写しを取り（列の表 `EditModelColumns`。BeginEdit の写しとは別の配列）、書いた行の受け入れは、読み戻しの前に写しと違う列（比べ方は setter と同じ `object.Equals`＝値オブジェクトは値・配列は参照）を控え、読み戻しの後に戻す。戻した列があれば Updated、組み立ての後に印を付けた行は `Removed` のまま（足して消した行の印 `_removedWhileAdded` は外して通常の削除にする）、どちらでもなければ Unchanged。読み戻しは先に行の編集を打ち切る（値は戻さない）。
    - 入力文字列も組み立てのときの写しと違う列（序数の比較）を控え、確定値を戻して入力を確定値から作り直した後に、控えた入力をバインディングの setter で戻す（`RestoreEditsMadeSinceApplied`）。戻す前の確定値を覚え、戻した入力が違う値（比べ方は控えるときと同じ `object.Equals`）に変換されたら、確定値を元へ戻して入力を確定値から作り直す（確定値が勝つ）。変換できない入力（変換のエラーと一緒に残る）と同じ値の別の綴り（100 に対する `100.0`）は打ったまま残す。違う値に変換される入力は、確定値より古い（保存のフックが列に別の値を書いた・後の編集が入力を変えずに値を変えた）。setter に任せると、利用者が上書きしていない値を古い入力が黙って戻す。
    - 組み立てのとき変換のエラーを持っていた列は、受け入れの時点でもまだ変換のエラーを持っていれば、入力が写しと同じでも控える入力に数える（写しの `_appliedUnconverted`）。変換できなかった入力は変換した値を持たず、読み戻した値に負ける相手が無いので、組み立ての後に打ったものと同じく残す。保存する値は確定値（打つ前の値）のまま。数えないと、読み戻しが利用者の打った文字列と変換のエラーを黙って消す。
    - ガード：`table:EditModelScenarios` の em-row-edit の行 `accept-saved-input-same-value-hook-rewrites`・`accept-saved-input-derived-value`（違う値に変換される入力は確定値に負ける）・`accept-saved-input-same-value-keeps-spelling`・`accept-saved-input-unconvertible-keeps-error`（打ったまま残る対照）・`GeneratedRuntime/EditModelOps`（組み立ての前と、保存が投げた後の組み立て直しの前に打った変換できない入力＝表明 InputKept）。
    - コレクションの受け入れは、外す・受け入れる・追跡から外すを全部決めてから当てる（受け入れが記録を捨てるので、順に当てると後の判定が記録を読めない）。削除が保存されたかは、組み立てた Entity が削除だったかも見る。印・追跡中の要素も、実体が書かれた（`AppliedRowWritten`＝削除でなく変更なし）なら読み戻して版を新しくし、追跡中の要素の戻す状態（`PriorState`）を受け入れた状態にする（組み立ての前に印を付けて外した要素は除く）。
    - 保存用の組み立ての後に外した新しい行は、保存が挿入しうるので追跡する（`TrackRemoval`）。挿入されていれば追跡に残って次の保存が消し、されていなければ受け入れで去る（`RemovedItems` と `HasChanges` は受け入れまでこの行を含む）。保存が投げたときは追跡に残り、次の保存用の組み立てはこの行を入れず（Mapper の `CreateEntities` の `IsDiscardedNewRow` の絞り込み）、その保存の受け入れで去る。絞り込みを外すと、組み立て直したグラフが店に無い行の削除を持ち、EF Core のグラフ保存が断る。
    - 組み立ての後に差し替えた単一の子は、`ChildLink` が組み立てたときの子（`RememberBuilt`）を覚えていて、書かれていれば受け入れる。受け入れないと、版の古いその子を付け直した保存が同じ主キーの挿入か偽の競合になる。
  - 削除を保存した子を追跡から戻すとき（`MarkSubtreeAdded`）、印の付いた子孫は Added にせず足して消した行と同じ状態にし（`MarkDescendantAdded`）、その下の部分木も同じく挿入の対象にする（印の子孫を後で `MarkAdded` すると、下の印の無い行も一緒に挿入する）。部分木の記録は捨てる（消えた行を書いた行と読ませない）。Added にすると、親を戻した保存が利用者の消した子孫を挿入し、下の部分木を前の状態のまま残すと、印の子孫を戻した保存が下の行を店に無いまま Unchanged で残す。
  - ガード：`GeneratedRuntime/EditModelOps`（段 2 の編集・印・Remove を A＝組み立ての後・B＝受け入れの前に当てる列と、F＝保存が投げた後〔Before フックが投げる保存〕に当てて組み立て直す列と、段 4 の親の戻し。受け入れの後の表明 3〔HasGraphChanges〕は段 2 の手に依らず掛ける。受け入れの前の組み立ての削除は店にある行だけを名指す〔表明 7〕。投げた保存は店と HasGraphChanges・RemovedItems を変えない〔表明 8〕。既知の失敗は空）。判定役は EditModel の状態を読まず、自分の表（店と画面の意図）から期待を作る。mutation 実証済み（列を戻す・状態を決める・印の行を Removed のまま残す・足して消した印を外す・印と追跡中の書いた行の受け入れ・足して消した印の行のうち書いた行を残す判定（コレクションと単一の子）・戻した親の要素の子孫・差し替えた単一の子・組み立ての後に外した新しい行の追跡・戻す状態の更新を 1 つずつ戻すと、どれも 1〜8 群が赤。組み立て直しの絞り込みを外すと、新しい行の 3 群が F の Remove の列の表明 7 で赤）。根のコレクションの群（`customer-collection-saved`）が、Mapper のコレクションの受け入れと、削除を保存した要素を戻した後の子への手（MarkAdded・Remove）と、子孫の削除の印（注文・注文と明細）を流す。エンジンから届かない腕（戻した要素の単一の子）は、`EditModelOpSequenceNotGenerated` に Pending で宣言する。
  - Added・Updated のまま＝フックが飛ばした行は、状態を残す。
  - Removed＝削除した行。根と単一のカスケード子は、フックが飛ばした削除と見分けられないので削除済みとして扱う（docs の Save フックの節）。コレクションの子の削除は、親の Entity のカスケードの子に残っていればフックが飛ばしたとみなして削除待ちのまま残す（`Remove()` は追跡に、`MarkRemoved()` はコレクションに）。
  - 組み立ての後に削除を取り消した行（外した要素をコレクションへ戻す・`MarkRemoved()` を `CancelEdit` で戻す）を保存が消したときは、基底の `AcceptSaved` がその行と下の行を Added にする（`MarkSubtreeAdded`）。次の保存が挿入し直す。飛ばした削除かは呼び出し側が言う：Mapper の根の `AcceptSaved(editModel, entity, deletionSkipped)` は真偽値で、根のコレクションの `AcceptSaved(editModels, entities, deletionSkipped)` は Entity ごとの述語で受け（どちらも省略すると全部の削除を保存したとみなす）、子のコレクションは親の Entity のカスケードの子に残っているかで決める。単一の子はフックが飛ばした削除と見分けられないので削除したとみなす（既知の割り切り＝フックが飛ばした行を戻すと、次の保存が主キーの重複で名指しの例外になる。docs の AcceptSaved の節）。Added にしないと、取り消した行が Unchanged のまま残り、店から消えたまま次の保存も書かない。
  - ガード：`GeneratedRuntime/EditModelOps`（段 2 の取り消しの手〔コレクションへ戻す・`CancelEdit`〕を A・B に当てる列と、根を保存する群・単一の子でフックが削除を飛ばす形）。
  - 削除が保存に入った行（Entity が削除）の受け入れは、下のどのコレクションの削除の追跡も解く（`ReleaseSetAsideRows(all: !deletionSkipped)`）。削除を保存したとき（`all`）は、`Remove()` で外して追跡している行を全部追跡から外して部分木ごと挿入の対象にする（`MarkSubtreeAdded`＝コレクションが自分の要素の削除を受け入れるときと同じ。削除がその下の行も一緒に消した）。フックが削除を飛ばしたときは、外して追跡している新しい行（`IsDiscardedNewRow`）だけを外す（削除した行の下には何も挿入していない。保存済みの行は店に残るので追跡に残す）。単一の子は飛ばしたかが分からないので、いつも削除を保存したとみなす（上の既知の割り切り）。画面にある子（印の無い子）は変えない。コレクションの受け入れは、外して追跡している要素のうち削除を飛ばしたものも `AcceptSavedApplied(deletionSkipped: true)` で受け入れる（追跡には残る）。外すと、店に無い行（削除が消した子・入っていない新しい行）が親の `RemovedItems` に削除の追跡として残り、戻したときに挿入でなく削除の対象になる。
  - 削除を保存した印の要素がコレクションから去るとき、保存済みの行は `MarkDescendantAdded` で捨てる行の印を立て、下の部分木も同じく印を付ける（店に行が無い）。戻しても保存に入らず、`MarkAdded()` で下の印の無い行ごと挿入する。足して消した新しい行は記録を捨てるだけ。判定はコレクションの `SettleDeparted` の 1 か所で、同じ判定を通す入口は 2 つ（`AcceptSaved` の去る腕・`AcceptChanges()` の `RemoveAcceptedDeletions`）。印を立てないと、戻した行が `Removed` のままコレクションに入り、次の保存用の組み立てが店に無い行の削除を入れる（EF Core のグラフ保存は断る）。入口ごとに写すと片方だけが取り残される。
  - ガード：`GeneratedRuntime/EditModelOps`（孫の群で親を外し、組み立ての後に新しい明細を外し、親の削除を飛ばす保存と飛ばさない保存を受け入れる列と、段 4 の削除の印のある戻した要素の子の取り外し・受け入れで去った行の戻し〔段 3 が AcceptSaved と AcceptChanges の両方〕）。
- コレクションは 1 つのインスタンスを 1 回だけ持つ：`InsertItem`・`SetItem`（`Add`・`Insert`・`AddRange`・`InsertRange`・インデクサの代入）は先頭の `RefuseHeldElsewhere` の 1 か所で、同じインスタンスが別の位置にあれば位置を名指しした `InvalidOperationException` を投げ、何も変えない（追跡・Owner・状態のどれも）。`SetItem` は自分の位置（`allowedIndex`）だけを数えないので、要素をその位置へ置き直すのは断らない。範囲の操作（`AddRange`・`InsertRange`＝`InsertCheckedRange`）と初期の並びを受けるコンストラクタは、隣の `RefuseHeldOrRepeated` が並びを先に読み切って参照の辞書で 1 回だけ確かめ（すでに持つ要素と並びの中の重複）、当たれば何も入れずに断る。範囲の挿入は確かめた要素についてだけ `InsertItem` の検査を省き、CollectionChanged のハンドラが途中で要素を入れたら（`_insertions`）残りを 1 つずつの検査に戻す。通すと、同じ行を 2 回持つコレクションの保存・受け入れ・`RemovedItems` の意味が決まらない。範囲で 1 つずつ確かめると、n 個の `AddRange` が O(n²) になる。
  - ガード：`GeneratedRuntime/EditModelOps`（段 4 のコレクションにある要素の戻し＝断りと、断りの前後で店・HasGraphChanges・RemovedItems が同じ）。
- 外している間の編集：コレクションから外した要素（Removed）への編集は、`MarkUpdated` が印 `_editedWhileRemoved` に覚え、同じインスタンスを戻すとき（`Add`・`Clear()`）は `RestoreSetAside` が、外す前が Unchanged で印があれば Updated で戻す（Added・Updated・外す前に印を付けた行はそのまま）。印は行の状態が変わると消え、Removed のまま書いた行の受け入れでも消え（組み立ての後の編集は受け入れの戻しが数える）、`BeginEdit` が写して `CancelEdit` が戻す（行の状態の写しを戻しても Removed のままのとき、取り消した編集の印を残さない）。外すと、戻した行が編集した値のまま Unchanged になり、次の保存が編集を書かない（docs の Add し直しの段落）。
  - ガード：`GeneratedRuntime/EditModelOps`（外して編集し、戻す・`Clear()` で手放す・行の編集を取り消すを、段 1・位置 F・A・B・段 4 に当てる列と、編集しない・戻さずに保存する・新しい行の対照）。mutation 実証済み（`RestoreSetAside`・`MarkUpdated` の Removed の枝・`ClearItems` の戻し・`BeginEdit` の写し・`CancelEdit` の戻しを 1 つずつ戻すと赤）。書いた行の受け入れで印を消す腕は、エンジンの手が組み立ての時点の値へ戻す編集を作れず、偽の Updated も 2 回目の保存で同じ値を書くので、赤にならない（観測できない差）。
- 除外した無制限バイナリ列がある図は、EF Core のリポジトリを生成しない構成でだけ、生成 Mapper の `LoadSavedColumns` が読み戻しの前に Entity の除外列を未取得の値へ戻す（NOT NULL の非 VO＝空配列・NULL 許容＝null・NOT NULL の VO＝`null!`）。外すと、保存した Entity を使い回した次の保存が更新ガードで止まる。
  - EF Core を生成する構成（QuickER 版と併せる構成も）では出さない。EF Core は全列を読み書きするので、戻すと次の保存が空の値で blob を黙って消す（併せる構成で blob を持つ EditModel を QuickER 版で保存すると更新ガードが断る＝docs に明記）。
- Added のまま削除の印を付けた行（`IsDiscardedNewRow`＝RowState の setter が Added から Removed へ変わったときだけ立てる）は、Entity のグラフに入れない（コレクションは `CreateEntities` の絞り込み・単一の子は `IsLeftOutOfSave`）。入れると、キーが未入力の行は `Required` で例外になり、キーのある行は存在しない行の削除になる。受け入れはその行をコレクションから外す（挿入し直さない。単一の子はナビゲーションに残る）。
- ガード：`EditModelSaveRuntimeTestsBase`（ConcurrencyFixture・7 シナリオ × インメモリ・リモート・SQL Server・EF Core の派生）、`BinaryColumnEditModelRuntimeTestsBase.AcceptSaved_NewRowWithBlobs_NextSaveKeepsStoredBlobs`（QuickER 版 SQLite とインメモリの派生）、`BinaryColumnEfCoreSqliteRuntimeTests.AcceptSaved_ThenSaveAgain_KeepsStoredBlobs`、`CodegenCaseTests` の行 `exec-accept-saved-excluded-binary-override-*`（QuickER 版だけ・インメモリだけでは出て、EF Core だけ・QuickER 版と併せる構成では出ない）、`CrudParityInMemoryRuntimeTests.EditModel_SingleChildAddedThenMarkedRemoved_IsLeftOutOfTheSave`。mutation 実証済み。

### Save フックが無制限バイナリ列を書いたとき

- Save フックが無制限バイナリ列を書いたら、保存が書いた行のうち、フックが blob を書いた行の版だけをコミットの前に読み直し、コミットの後に反映する。
  - `SaveHookSession` は After に渡す context を内側の型 `WriteNotingContext` で包み、`WriteBinaryColumnAsync` が呼ばれたら（成否に依らず）書いた行（エンティティの型とキーの組）を `BinaryColumnWrites` に控える（ファイル糖衣はインターフェイスの既定実装が包みの `WriteBinaryColumnAsync` を呼ぶので同じく控える）。
  - 読み直すかは `RowVersionCollector.WasBlobWritten` の 1 か所が決める：同じ型の書き込みのキーを `IncludeKeys.Normalize` の形で行のキーと比べ、整数と Guid のキーだけを行ごとに照らす。文字列と `byte[]` のキー（SQL Server は照合順序で比べ末尾の空白を無視し、`binary(n)` は 0x00 で詰めるので、序数の比較では書いた行を見落としうる）と、書いたキーの形が行のキーと違うときは、その型の保存した行を全部書いたとみなす（保守側＝読み直しすぎの側）。
  - blob の書き込みは UPDATE が触らない列なので、行のほかの値はエンティティのままで正しく、版だけが進む。保存の文の `OUTPUT` が返した版のままでは、同じインスタンスの次の保存が偽の競合になる。
  - 型全体で読み直すと、フックが生 SQL で変えた同じ型のほかの行の版まで取り込み、その行の次の保存が生 SQL の変更を黙って上書きする（文字列と `byte[]` のキーの表には今も残る）。行で絞っても、フックが blob と生 SQL を同じ行に書いたときは読み直しがその行の生 SQL の変更を隠す（docs の After の節の制限）。
- `ExecuteSqlAsync` では立てない。SQL はどの列でも変えられるので、版だけを読み直すと、フックが書いた列を次の保存が古い値で黙って上書きする。行の全列の読み直しは、監査ログの行の追加というよくある使い方の保存を毎回重くするので採らない。SQL で保存した行を書くと、次の保存は従来どおり競合になる（docs で、Before でプロパティに入れるよう案内）。
- 読み直す範囲を変更のない行へ広げてはいけない。自分の UPDATE で守られていない行の版を取ると、読んだ後にほかの利用者がした変更を取り込み、次の保存がそれを黙って上書きする。
- 読み直した版をコミットの前にエンティティへ書いてはいけない（コミットが失敗すると DB に無い版が残る）。
- EF Core は blob を書けない（`WriteBinaryColumnAsync` は NotSupported）ので読み直しを持たない。インメモリは元から公開後のスナップショットから版を読み直す。
- SQL Server の読み直しは `src/QuickER.Runtime.SqlServer/CLAUDE.md`「Save フックが書いた blob の版の読み直し」、SQLite のセーブポイントは `src/QuickER.Runtime.Sqlite/CLAUDE.md`「無制限バイナリ列のストリーミング」。
- ガード：SQL Server の 2 者比較 `BackendParitySqlServerRuntimeTests` のケース（`hook-sql-stamps-same-row`・`hook-sql-stamps-saved-parent`・`hook-without-writes-no-reread`・`hook-audit-row-no-reread`）、`SaveHookAdoSqlServerBinaryWriteRuntimeTests`（行で絞る形の Theory＝キーの型 3 つ〔int の gadgets・文字列の folios・binary の seals〕× 生 SQL を書く先〔同じ型のほかの行・ほかの型〕と対照）、`SaveHookAdoSqliteBinaryWriteRuntimeTests`。mutation 実証済み（行の絞り込みを外すと int の 2 形、文字列・`byte[]` のキーも行ごとに照らすと文字列と binary のほかの行の形が赤）。

## 重複の事前チェックの NULL の規則

- 重複の事前チェックの NULL の規則は、方言の宣言を QuickER 版 Repository が共有の照合へ渡す。
  - `UniquenessChecker.CheckAsync` の `nullValuesCollide` の多重定義が本体。真なら NULL を含む組も照合する（等値の条件は、値の側の null を `IS NULL` へ補償する翻訳を通るので、同じ構成列に NULL を持つ行が見つかる）。
  - 方言の規則は `RepositoryDialectVariables.UniqueConstraintNullsCollide`（SQL Server＝true・SQLite＝false。テンプレート変数 `dialect_unique_nulls_collide`）で、方言の Repository の `CheckUniquenessAsync` だけが渡す。EF Core とインメモリは引数の無い多重定義（NULL を含む組を外す）のまま（EF Core は SQL Server でも外す＝docs の実装先の違い）。
  - 外すと、SQL Server の UNIQUE 制約が断る 2 行目の NULL を事前チェックが見落とし、同期の `ExplainRefusalAsync` が断られた書き込みの理由を見つけられず、元の例外（2627）を投げ直して毎回止まる（Versioned＋ServerWins だけは送らずに捨てるので止まらない）。EditModel の `ValidateUniquenessAsync` も同じ照合を通る。
- ガード：`SyncSupportAdoSqlServerFixtureRuntimeTests.NullUniqueValueTakenOnServer_IsReportedOrSettled`・`ServerCheckUniqueness_ComparesNullsAsValues`、`SyncSupportRemoteAdoSqlServerFixtureRuntimeTests.NullUniqueValueTakenOnServer_IsReportedOverHttp`、`UniquenessCheckRuntimeTestsBase` の 3（期待は SQL Server の派生 `UniquenessCheckAdoSqlServerRuntimeTests` が上書きする＝条件スキップでなくサブクラスで分ける）と同じ派生の `ValidateUniqueness_SecondNull_IsReported`、`UniquenessGenerationTests.CheckUniqueness_PassesDialectNullRule`。図は SyncFixture の `sync_markers`（NULL を許す単一列と 2 列の複合の一意制約）。mutation 実証済み。
- 重複事前チェックの契約と実装は基底に 1 回だけ置く（宣言はランタイム共通の `IRemoteRepositoryCore<TEntity,TKey>`、実装は 4 つのリポジトリ基底と `HttpRemoteRepositoryCore`）。per-entity に残るのは `UniquenessConstraintSet<TEntity>` と `CollectCustomUniquenessChecks` partial フックへの橋渡しのみ。基底の実行順は「制約テーブル→カスタムフック」。

## Include とカスケード削除のキー照合

- Include とカスケード削除の CLR 側のキー照合は `IncludeKeys.Normalize` を通す。主キーと外部キーの CLR の型は一致するとは限らない（SQLite の `INTEGER` 主キー＝long を `INT` の外部キー＝int が参照する・両端の値オブジェクトの型が違う）。箱詰めした値は `(object)1L` と `(object)1` が等しくならないため、素の値で辞書を引くとナビゲーションがエラーなしに空になり、インメモリのカスケード削除は子を消し残す。
  - 正規化は、値オブジェクトを開き、long に収まる整数を long にそろえ、`byte[]` をバイト列の 16 進文字列にする（配列は参照で比べられ、同じキーの 2 回の読み出しが一致しない）。Core 在住。
  - 正規化した値は突き合わせ専用。SQLite の `IncludeLoader` が子の IN 句へ束縛するのは元の値（`binary` のキーだけはバイト列、それ以外は従来どおり正規化した値）。16 進文字列を束縛すると列のどの値にも一致しない。
  - SQLite の `IncludeLoader` の 3 か所とインメモリの `IncludeAttacher`・`InMemoryCascade` が共有する。SQL Server は FOR JSON の相関で SQL 側が比べるので該当しない。
- SQLite の 3 か所の扱いは `src/QuickER.Runtime.Sqlite/CLAUDE.md`「Include のローダ（IncludeLoader）」、インメモリは `src/QuickER.Runtime.InMemory/CLAUDE.md`「ストアのキー比較」。
- ガード：`TranslatorParity{AdoSqlServer,AdoSqlite,InMemory}RuntimeTests` の `IncludeAcrossKeyTypes_AssemblesRelations` / `CascadeDeleteAcrossKeyTypes_RemovesChildren`、`IncludeKeysTests`。mutation 実証済み。

## 更新できる列が無い表の UPDATE

- 更新できる列が 1 本も無い表の UPDATE は、キー列を自分自身へ代入する（`EntitySaveMetadata.Build` の `updateSetClause`）。
  - キー列と、更新から外れる列（行バージョン・計算列・除外したバイナリ列）だけの表で、代入を素のまま `string.Join` すると `UPDATE t SET WHERE …` になる。その表の `UpdateAsync`・グラフ保存の更新・同期の後勝ちの再生が必ず構文エラーになる。SQLite では主キーだけの `tags(name TEXT PRIMARY KEY)` というありふれた形。
  - 自己代入にしたのは、影響行数・版の照合（`AND [row_ver] = @original_row_version`）・`OUTPUT INSERTED` を読む全経路をそのまま使えるため（SELECT による照合へ切り替えると、影響行数を読む非版の経路が成り立たない）。
  - 実 SQL Server で確かめた前提：同じ値への主キーの更新は `ON UPDATE CASCADE` を実行しない（子の行は書き換わらず、子の rowversion も進まず、子の UPDATE トリガーも動かない。値を変える更新では子の版が進みトリガーが動くことを対照として確認）。NO ACTION の外部キーに参照された主キーでも拒否されない。その表自身の行は更新されるので、版つきの表では版が進む。
  - 既知の制限：主キーが IDENTITY の取込表は自己代入を拒否されるので更新できない（DB の自動採番は対象外）。
- UPDATE の WHERE のキーと版は、SET の列のパラメータ（`@{プロパティ名}`）と重ならない名前で束縛する（キーは `UpdateKeyParameterName`＝`@key_id`、版は `OriginalRowVersionParameterName`＝`@original_row_version`。どちらも `EntitySaveMetadata` の定数の 1 か所）。生成器が付けるプロパティ名は先頭の後ろに `_` を持たないので、この 2 つの名前とは重ならない。DELETE・SELECT・Stream はキーを `@id` のまま束縛する（SET の列のパラメータを持たない）。
  - 重なると、キーでない列のプロパティが `Id` か `OriginalRowVersion` の表の UPDATE が、SQL Server ではパラメータ名を大文字小文字を区別せずに比べるので、同じ名前の 2 回目の宣言（Msg 134）で断られる。
  - ガード：`BackendParitySqlServerRuntimeTests` のケース `key-shape-id-named-columns`（ConcurrencyFixture の `things`・`thing_parts`＝`id` と `original_row_version` の列を持つ親子）。mutation 実証済み（キーか版の名前を `@id`・`@originalRowVersion` に戻すと、このケースだけが赤）。
- ガード：`UpdateSqlWithoutAssignableColumnsTests`（両方言の文・版つきの照合と OUTPUT・列のある表は不変）、`TranslatorParity{AdoSqlServer,AdoSqlite,InMemory}RuntimeTests` の `UpdateOfKeyOnlyTable_ReportsWhetherTheRowExists` / `UpdateOfVersionOnlyTable_Succeeds`、SQL Server だけの `VersionOnlyTable_GuardsTheVersion`。mutation 実証済み。

## ドライバが返した値の型変換

- ドライバが返した生の値の型変換は `Convert.ChangeType` 単独に任せない。`TimeSpan` / `Guid` / `DateTimeOffset` / `DateOnly` / `TimeOnly` は `IConvertible` を実装しないので、これらを TEXT で返すドライバ（Microsoft.Data.Sqlite は 5 種すべて TEXT 格納）では、値の中身に関係なく必ず `InvalidCastException` になる。SQL Server の ADO は型付きで返すので型一致で素通りし、単体テストでも露見しない。
- 共有変換は `RawValueConverter.ConvertRaw`（Core パッケージ収載）。次の経路が通る：
  - 値オブジェクトの再ラップ（`SqlValueObjectActivator.ResolveFactory`）。
  - 生 SQL スカラー（`RawSqlMapper.ConvertSingleValue`）。
  - 生 SQL 射影 DTO（`RawSqlMapper.CoerceProjectionValue`）。
  - EF Core 版の生 SQL のエンティティ取得（`EntitySaveMetadata.SetColumnValue` の EF Core のスコープ＝`ef_core` かつ SQLite の QuickER 版 Repository を同居させない構成。値オブジェクトでない列を `ConvertRaw` へ通す）。
  - 同期のキーのテキストの読み取り。
  - 方言エンジン側の `EntitySaveMetadata.CoerceScalar`（SQLite 専用・素の列用）も `ConvertRaw` への委譲。変換失敗だけを SQLite の文言の `InvalidOperationException` へ包む。
- 列挙型と、ドライバが `DateTime` / `TimeSpan` で返す `DateOnly` / `TimeOnly` も `ChangeType` の手前で扱う。列挙型は `Type.GetTypeCode` が基底の整数型を返すので、`ConvertInput` の数値の解析より前に分岐する。時刻を持つ `DateTime` と 1 日の範囲外の `TimeSpan` は、切り詰めずに拒否する。
- 外から来た値（`ConvertInput`＝値オブジェクトの `TryCreateFrom`・`ReadCell`）だけは、整数の型（列挙を含む）へ小数部のある `double`・`float`・`decimal`（NaN・無限大を含む）を丸めずに `FormatException` で断り、`TryCreateFrom` が変換不能のエラー 1 件にする。整数の値（表計算の数値セルの `2.0`）は通す。判定は共有の `HasFractionalPart` 1 つで、`ConvertCore` の最後の `ChangeType` の前と列挙の腕（`ConvertEnum`）が通す。`ConvertRaw`（DB から来た値）は今の丸めのまま。ガード：`table:ValueObjectScenarios`（行 `readcell-*-rejects-*`・`readcell-*-from-whole-*`・`readcell-decimal-accepts-*`・`convertraw-int-from-fractional-double-still-rounds`・`convertraw-enum-from-fractional-decimal-still-rounds`）
- `ConvertRaw`（DB から来た値）だけは、日時の TEXT を `AdjustToUniversal`（オフセットつきは UTC・なしは Unspecified）で読み、16 バイトの `byte[]` を `Guid` として読む。Microsoft.Data.Sqlite の `GetDateTime` / `GetGuid`（GetById・GetAll の速い読み取り）と同じ読み方にそろえる。外すと、同じ格納値が `Query()`・値オブジェクトの再ラップ・生 SQL では Local の日時になり、BLOB の Guid は読めない。`ConvertInput` は人が書いた値なので対象外。
- 行マッピング `SetColumnValue` は「VO は `Wrap`・それ以外は `CoerceScalar`」で分岐する（SQLite の値オブジェクトありの `MapEntityObject` は列ごとにこれを呼ぶ）。VO 有効時に無条件 `Wrap` にすると、`ISqlExecutor.QueryBySqlAsync<TEntity>` へ渡された手書きエンティティの素の列に格納値の文字列がそのまま渡り `ArgumentException` になる。
- 格納値を値オブジェクトが拒んだときは、どの読み取り経路でも列を名指しする。文言の正本は `EntitySaveMetadata.ColumnMappingFailure`（`InvalidOperationException`・内側が `ValueObjectValidationException`）。経路は 3 つ：`SetColumnValue`、速い読み取り（`BuildColumnAssign` の値オブジェクトの分岐が `Create` を式木の `TryCatch` で包む）、SQL Server の FOR JSON（`src/QuickER.Runtime.SqlServer/CLAUDE.md`「Include の無い取得と FOR JSON」）。
- ガード：`RawValueConverterTests`、`ValueConversionAdoSqliteRuntimeTests`（CI 常時。「値オブジェクトが拒む格納値はどの経路でも列名つきの例外になる」を含む）、`TranslatorParityAdoSqliteRuntimeTests.RawSqlEntity_MalformedStoredText_ThrowsInvalidOperationWithFormatInner`、`EfCoreRawSqlValueConversionTests`、`IncludeGraphAdoSqlServerRuntimeTests`。mutation 実証済み。

## 接続を指定して行を読み書きする契約（ILocalRowStore）

- Core の公開の契約 `ILocalRowStore`（`ISqlBatchExecutor` の直後・`_04_RepositoryContractCore.scriban`）。同期のエンジンがローカルの行を、自分が開いた接続の上で、自分が始めたトランザクションの中で読み書きする口。
- 方言中立。署名は BCL の型（`DbConnection`・`DbException`・`Task`）と `EntityBaseCore` だけで、ドライバの型を名指ししない。
  - 操作は `CreateDedicatedConnection`（プールしない・開く前の接続）・`IsUniqueViolation`（一意な値が取られているか）・`FindAsync`・`ExistsAsync`・`InsertAsync`・`UpdateAsync`（行を上書きして行があったかを返す）・`DeleteAsync`。
  - 表の全部の主キーの列挙 `ListKeysAsync`（順は決めない）と、DB が返した生のキーの値をエンティティのキーの型へ変える `ConvertKey`（行の読みと同じ変換。行の有無は問わない）。
  - 除外した無制限バイナリ列の長さ `ReadBinaryLengthAsync`・読み `ReadBinaryAsync`・書き `WriteBinaryAsync`。どれも除外した無制限バイナリ列だけを受け付け（ほかのプロパティは `ArgumentException`）、内容をまとめてメモリに持たずに区切りごとに流す。書きの長さの規則は Repository の Stream アクセサと同じ（長さちょうどのバイト数を要求する）で、失敗した書き込みは列を元のまま残し、呼び出し側のトランザクションは続く。
- 実装は方言のエンジンの側に置く（今は SQLite の `SqliteLocalRowStore`・→ `src/QuickER.Runtime.Sqlite/CLAUDE.md`「ローカルの行を読み書きする口（SqliteLocalRowStore）」）。
- どの操作もトランザクションを始めも終わりもしない。呼び出し側が接続を開き、SQL の文（SQLite なら `BEGIN IMMEDIATE`）で始め、同じ接続を全操作へ渡し、自分で終える。
- 出す条件は `sync_support || runtime_package_export`（同期を生成する構成か、パッケージ用ソース＝`Runtime.g.cs`）。同期を使わない構成の生成物には出ない。
- 行の対応づけ（値オブジェクト・日時・除外した無制限バイナリ列）は同じエンジンの Repository と同じ。ここだけに別の写しを作らない。
- ガード：`CodegenConfig/Cases` の行 `exec-sync-local-row-store-on-sqlite`・`exec-sync-quoted-names-local-row-store-on-sqlite`・`exec-sync-local-row-store-value-object-key-on-sqlite`・`exec-sync-local-row-store-string-key-on-sqlite`・`exec-sync-local-row-store-without-excluded-columns-on-sqlite`。公開 API 面は `QuickER.Runtime.approved.txt`。

## 値オブジェクト

利用者向けの意味論と手書きの値オブジェクトのレシピは `docs/code-generation-extending.md`（.ja）の「値オブジェクト」の各節。

### Create / TryCreate / Validate

- 値オブジェクトの `Create` / `TryCreate` / `Validate` の本体は `ValueObjectBaseCore<TSelf, TValue>` に 1 回だけ置く。各型は `New`＋`ValidateCore` の明示的実装と partial フック宣言（`OnValidate`・`GetDefinedInstance` / `ConvertCustomInput`・`ConvertAbsentInput` のブリッジ込み）だけを持つ。基底クラスから継承した静的メソッドが `static abstract` インターフェイスメンバを満たすことに依存する。
- この構造のため、`Create` をリフレクションで名前解決する箇所（`SqlValueObjectActivator.ResolveFactory`・materializer の `ResolveValueObjectReader`＝SqlServer / Sqlite の 2 エンジンに展開）は `BindingFlags.FlattenHierarchy` 必須。外してもビルドは通るが、基底宣言の静的メンバが見えなくなり、`Wrap` は生値を素通しし、高速経路は静かに `SetColumnValue` フォールバックへ落ちる。
- `IValueObject<TSelf, TValue>.New` は検証済みの値だけを受け、直接呼ばない（XmlDoc と docs に明記）。直接呼ぶと検証も `[DeclaredInstance]` の引き当ても通らない（`table:ValueObjectScenarios` の行 `new-direct-declared-outside-set-is-built`・`new-direct-declared-value-is-another-instance` が今の挙動を固定する）。`[EditorBrowsable(EditorBrowsableState.Never)]` はメタデータ参照越しの補完にだけ効くので、パッケージ参照モードでだけ隠れる。
- ガード：`HandwrittenValueObjectTests`（A-1 の 4 ケース）。mutation 実証済み。

### 検証規則

- 検証規則の本体は Runtime の共有ルールクラス 4 つに 1 回だけ置く：`ValueObjectRules`（必須チェック。bool 返しで後続規則を打ち切る）、`ValueObjectStringRules`（MaxLength・半角英数＋許可記号〔記号なしの多重定義も〕・ASCII の印字可能な文字・正規表現の全体の一致・メール実用検証）、`ValueObjectNumberRules`（整数桁数・範囲）、`ValueObjectDecimalRules`（precision / scale・Pow10 テーブル比較）。
  - per-VO の `ValidateCore` は、共有ヘルパ呼び出し（定数は引数渡し＝総称ディクショナリ参照を増やさない）＋ `OnValidate` の定型のみ。
  - 文言フック 5 種（`Customize{MaxLength,Scale,Precision,ValueRequired}ErrorMessage`＋`CustomizeDisplayName`）は代替の拡張点を新設せず廃止した。文言の正本は `ValueObjectValidationMessages`（全エントリの第 1 引数が displayName。既定文面には埋め込まない。差し替え側が分岐・埋め込みに使う材料として渡す）。
  - 型ごとの文言・表示名は `displayName == XxxValue.DisplayName` 比較 / `GeneratedDisplayNames.Resolve` の `nameof(Entity.Prop)` 比較で行う（型・プロパティが消えるとビルドエラーになるのでコンパイル安全）。
- 拡張点の一般基準は「他の手段で実現不能な生成パイプラインへの挿入のみ。ただし上位基準は利用者の使いやすさ」。意味系フック（`OnValidate` / `GetDefinedInstance` / `ConvertCustomInput`）は存続する。汎用検証ヘルパ（桁数・範囲・半角英数・ASCII の印字可能な文字・正規表現の全体の一致〔最初の一致が値の先頭から末尾まで届くこと。アンカーの無いパターンの選択は最初の一致で断る＝XmlDoc と docs に明記〕・メール〔'@' 1 つ・前後非空・空白なしの実用最小で、RFC 完全検証は意図的にしない〕）は、利用者の `OnValidate` から呼ぶ public API。
- 成功経路の割り当てゼロ（`ref List<string>?` 素通し）は共有後も維持する（割り当て実測テストが固定）。

### 生値変換の型独自入力

- 生値変換の型独自入力（`TryConvertCustomInput`）は、基底の `TryCreateFrom` が `TSelf.` 経由で照会する。具象型名で 4 引数 `TryCreateFrom` を呼んでもフックが効くのはこの照会があるから。per-VO 側の実装だけで受ける形へ変えると、型名呼びが基底の継承メソッドへ静的束縛されて迂回が再発する。
- 利用者拡張は生成 VO では partial フック（`GetDefinedInstance` / `ConvertCustomInput`）経由にする。`TryGetDefined` / `TryConvertCustomInput` の明示的実装を利用者 partial に直書きすると、生成ブリッジと衝突してコンパイルエラーになる（意図的。シグネチャ間違いが静かな no-op にならない）。
- フックの中から `Create` / `TryCreate` / `TryCreateFrom` / `CreateFrom` を呼ぶと再帰になり、catch 不能の StackOverflow を起こす（XmlDoc と docs に明記）。
- 空欄入力の型引き取り（`TryConvertAbsentInput` / partial フック `ConvertAbsentInput`）も同じ構造にする。基底 `TryCreateFrom` の空欄早期リターンの内側で `TSelf.TryConvertAbsentInput` を照会する。`ConvertCustomInput` の契約「raw は非空欄」は不変（空欄をそちらへ流す形に変えない）。
  - 効くのは `TryCreateFrom` / `CreateFrom` だけで、EditModel の空欄入力（`TryCreate` 経路）と DB の NULL には効かせない（意図的な非対称。docs の値オブジェクト節に明記）。
- ガード：`ValueObjectScenarioTests` の行（vo-same の `convert-hook-*`〔全呼び形〕・`bridge-generated-trycreatefrom-four-args-custom`〔実生成 VO のブリッジ〕・`readcell-defined-name-*`〔名前からの生成〕・`absent-hook-*`・`absent-bridge-generated-*`・`absent-handwritten-*`、vo-call の `trycreatefrom-blank-*`〔未実装型の挙動不変〕）、`ValueObjectAbsentInputTests`（割り当てゼロ）。mutation 実証済み。

### 定義済みインスタンス（[DeclaredInstance]）

- 定義済みインスタンスの宣言的定義（`[DeclaredInstance]`）は、フックの差し込み口を消費しない別駅として基底に実装する。実体は固定ランタイムの `DeclaredInstanceRegistry<TSelf, TValue>`（internal）で、属性付き public static readonly 自型フィールドを初回 1 回リフレクションして線形走査表にする。属性なし型はフラグ 1 つで素通りする。
- 挙動に関わる照会は基底の 2 箇所：`Materialize` の「フック→レジストリ→new」の 3 段と、`RunValidation`（`ValidateCore`＋メンバーシップ検査。Create / TryCreate / Validate の共有ボディ）。ほかに `GetDeclaredInstances` / `DeclaredDisplayName` の読み出し口がある。
- per-VO 生成出力はこの機能に 1 バイトも関与しない。新しい partial フックを足さない（機構をフック実装として per-VO へ移すと、利用者の同名フックとコンパイル衝突する。ソースジェネレータ案を退けた理由「OnValidate / GetDefinedInstance の実装は 1 つ制約」を構造的に回避する設計）。
- 壊すと静かに回帰する判断 4 つ：
  1. 安全弁：走査中に null のフィールドを見たら、キャッシュせず null を返す。フィールドを `Create` で初期化した型の静的初期化中に走った走査が不完全な表を固定すると、以後その型の集合が永久に欠ける。
  2. `ValidateMember` の null ガードは `_valueIsNullable &&` が必須。非制約ジェネリックの `value is null` は Debug / tier0 で値型をボックス化し、生成ホットパスの割り当てゼロが破れる。
  3. 検査は `ValidateCore` の後に追加で走る（置き換えると OnValidate との合成が壊れる）。引き当てはフック優先。
  4. byte[] は走査時 fail-fast（`EqualityComparer<byte[]>` は参照等値なので、集合が静かに壊れる）。不正な形（非 readonly 等）・重複値も初回使用時に fail-fast（黙って無視しない）。走査は公開でない・インスタンスのフィールドも列挙し、印があれば値を読む前に同じ検査で断る（公開の静的なものだけを列挙すると、private・internal・インスタンスのフィールドの印が黙って集合から外れる）。ガード：`table:ValueObjectScenarios`（行 `first-use-declared-private-static-field`・`first-use-declared-internal-static-field`・`first-use-declared-public-instance-field`・`first-use-declared-private-instance-field`・`first-use-declared-wrong-type-field`）
- 既知の検出不能境界：初期化子なしの属性フィールド（恒久 null）は、「cctor 実行中の null」と原理的に区別できない（静的コンストラクタの完了状態を問う公開 API が無く、`RunClassConstructor` は再入でも完了済みでも同じ no-op）。fail-fast 対象に含めず、docs / 属性 XmlDoc へ明記し、挙動（初期化子なしのフィールドは検出されず、集合は無音で無効のまま）をテストで固定する。コンパイラの CS8618 / CS0649 が利用者側の検出網。
- 入力表記の追補（`InputText` / `ClaimsAbsent`）：基底 `TryCreateFrom` の 2 駅を拡張する（空欄：フック→`ClaimsAbsent`→null／文字列入力：フック→`InputText`→通常変換。いずれもフック優先を維持）。
  - 照合は Ordinal 完全一致・Trim なし・provider 不参照・string 入力のみ。非文字列は通常変換→Materialize のレジストリで同じインスタンスへ解決する。
  - `[Display]` の名前は入力として受けない（表示ラベルと入力記法の分離）。将来の自動パース混入を vo-call の行 `trycreatefrom-display-name-not-input` が検知する。
  - fail-fast は 3 種追加：`InputText` 重複・`ClaimsAbsent` 複数・空文字 `InputText`（空欄述語に先取りされ絶対に一致しない設定）。
- ガード：`ValueObjectScenarioTests` の宣言済みの行（vo-call・vo-same・vo-first-use と、入力表記の `inputtext-*`・`claimsabsent-*`・`hook-precedes-*`）、`ValueObjectDeclaredInstanceTests`（一覧・内部配列・静的初期化中の走査・初期化子なし・割り当てゼロ）、`ValueObjectDeclaredInputTests`（割り当てゼロ）。mutation 実証済み（`RunValidation` の検査除去と `Materialize` のレジストリ照会除去は独立の両アーム）。

### GuidKey の長さ検証

- GuidKey 値オブジェクトの長さ検証は、素通しした MaxLength が駆動する。GuidKey のとき MaxLength を無条件 null 化すると、「長さ検証は VO が担うから Entity へ `[MaxLength]` を出さない」という内部契約が破れ、検証がスタック全体から消える（宣言幅超過が INSERT の切り詰めエラーで初めて露見する）。`_01_ValueObjects.scriban` の既存 emission（`vo.max_length` 駆動）がそのまま効く。
- 列幅が正の値かつ 36 未満は生成時 Warning（`CodeGen_Warning_GuidKeyColumnShorterThanGuid`）で名指しする（引数なし `Create()` の採番 36 文字が必ず検証例外になるため。生成は続行）。Error にしない：`UseGuidKeyForStringPrimaryKey` は図の全 string PK に効くグローバル指定で、GUID を意図しない短い string PK（コード表等）が混在する図で機能ごと使えなくなる。手動キー供給の運用は正当。
- ガード：`CodegenCaseTests` の行 `probe-guidkey-create-generates-unique-guid` と生成テスト 3 本・`table:ValueObjectScenarios`。mutation 実証済み。
