# QuickER.Runtime の詳細：EditModel

索引は `src/QuickER.Runtime/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## EditModel のロード意味論と検証経路

### 確定値が正本

- 確定値が正本で、`BindingXxx` はその表示投影。
  - Mapper の `ApplyToEditModel` は Entity の値を確定値プロパティへ直接代入する（そのため確定値の setter は `private` でなく `internal`）。
  - `RevertInput()` が入力文字列を確定値から導出する。入力文字列の再パースを経由しないので、`DateTime` の秒未満や `Kind` のように表示形式が表せないものが落ちない（無損失ロード）。
- 確定値が変わったかの比べ方は `EditModelBaseCore.ConfirmedValueEquals` の 1 か所だけが持つ（型の既定の等値＋`DateTimeOffset` は値オブジェクトの中も時差まで）。生成の setter・`EditsMadeSinceApplied`・`RestoreEditsMadeSinceApplied`・主キーの打ち直しの判定が通す。`DateTimeOffset` の等値は瞬間だけを比べるので、素の等値へ戻すと、時差だけの編集が黙って捨てられる。decimal の綴り（`1.0` と `1.00`）・`DateTime` の Kind は列の値が同じなので変更に数えない。重複の検査は DB の一意制約と同じく瞬間で比べるので、ここを通さない。
  - ガード：`CodegenCaseTests` の行 `exec-edit-model-stored-values*`（手順 `edit-model-offset-only-edit`）。mutation 実証済み（時差を比べない・値オブジェクトの中を見ない・3 か所を 1 つずつ素の等値へ戻すと赤）。
- 行編集のキャンセル（`CancelEdit`）も確定値を正本にする。
  - `BeginEditCore` が確定値を基底の `_valueSnapshot`（`object?[]`・列テーブル順）へ、行の状態の控えを `KeepRowForCancel` で退避する（`src/QuickER.Runtime/CLAUDE.row-state.md`「行の状態の控え（RowFacts）」）。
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

### 別の親への移動

- 保存済みの行を元の一覧から外して別の親の下へ入れたら、削除でなく移動として保存する。行は自分を削除として追跡している一覧を覚え（`_removalTrackers`）、親の下へ入れる口（一覧の挿入・置き換え・範囲の挿入・一覧ごとの代入〔`OwnerModel`〕・1 対 1 の代入〔`SetChild`〕）が、断りの検査の後に `CancelRemovals` で全部の追跡を解いて外す前の状態へ戻す。解かないと、行が `Removed` のまま新しい親の下に入り、画面には見えているのに次の保存が消す。検査の前に解くと、断られた手が元の一覧の削除を取り消す。
- 先に別の親へ入れてから元の一覧で外す順も移動にする。一覧から出る口は全部 `IsHeldElsewhere`（持ち主が自分でなく、親を持つ）を先に聞き、当たれば手放すだけで、追跡も、今の持ち主と親の消去もしない（`StaysElsewhere`・`LetGo`）。1 対 1 の子も、親がまだ自分のときだけ親を消す。
- 親を持たない一覧へ入れても移動とみなさない（追跡を残す）。外した行をごみ箱の一覧に並べる画面で、並べただけで削除が取り消されるのを防ぐ。
- 店での親（`_storedBelow`）と違う親の下に居る行は Updated と読む（`src/QuickER.Runtime/CLAUDE.row-state.md`「店での親」）。読まないと、外部キーを直し忘れたとき、ほかに変更の無い保存は整合の検査の前に終わり、画面だけが移って何も知らされない。移す順（元を先に空にする・受け入れの前に移す）にも、同じ親の 2 つの一覧の間の移動にも依らない。元の親へ戻した行は、ほかに変更が無ければ Unchanged に戻る。
- 組み立ての後に移した行は、組み立てた場所の受け入れが決着させる（`src/QuickER.Runtime/CLAUDE.accept-saved.md`「AcceptSaved」）。
- 守っていない形：親と一緒に読み込んでいない行は店での親が分からないので、一度も親の下に居ない間に別の親の下へ入れても Updated にならない（外部キーを直せば、その編集でなる）。
- 居場所の列（`GeneratedRuntime/EditModelPlaces`・`GeneratedRuntime/EditModelMoves`・`GeneratedRuntime/EditModelAccepts`・`GeneratedRuntime/EditModelAways`・`GeneratedRuntime/EditModelOrigins`）が未修正として受けている形がある。親を持たない一覧に並べた行の持ち主の取り違え、消した親の下へ移した行の残り、直し忘れを断らない移動の順など。一覧は `EditModelPlaceKnownFailures`（項目ごとに起きること・当たる本数・集まりの要約値）で、直したら項目を消す。
- 公開の口を足したら、`EditModelPlaceEntrances` に「手がある／状態を変えない（理由）／作らない（理由）」のどれか 1 つを宣言する。宣言の無い口・実在しない口・どの列も流さない手は赤（`EditModelPlaceEntranceTests`）。
- ガード：`GeneratedRuntime/EditModelPlaces`（1 行を持つ一覧の作り方 × 外す手 2 つ × 片づけの全積）・`GeneratedRuntime/EditModelMoves`（移す入口 × 先の親の状態 × 時点 × 外部キー × 後の手の全積）・`GeneratedRuntime/EditModelAways`（行が一覧から外してある間の印・編集の手と、戻した後の手の全積）・`GeneratedRuntime/EditModelOrigins`（移した行の移す前の親の状態の全積）・`GeneratedRuntime/EditModelOps`（明細を別の注文へ移す手〔外してから足す・足してから外す〕）・`table:EditModelScenarios` の行（`move-keeps-edits-and-mark`・`move-without-foreign-key-refused`・`move-back-to-same-parent-is-unchanged`・`move-refused-keeps-tracking`・`move-whole-list-to-other-parent`・`move-added-first-kept-in-both-refused`・`removed-row-in-parentless-list-still-waits`・`shown-in-parentless-list-too-is-still-deleted`・`single-moved-keeps-new-parent` ほか）・`CodegenCaseTests` の手順 `edit-model-two-lists-of-one-parent`・`edit-model-move-between-links`・`edit-model-sync-local-save`。mutation 実証済み。
  - 行の等しさを主キーへ変えた型でも、一覧の操作がその行自身に当たる：`GeneratedRuntime/EditModelRowIdentity`・`rule:runtime-row-equality-lookups`（未修正の所は既知の失敗に載る）。

### 保存済みの行の主キー

- 保存済みの行（`HasStoredRow`＝保存先の値を覚えていて、Added でも捨てる新しい行でもない）の主キーの打ち直しは、書く前に断る。主キーは UPDATE・DELETE の WHERE に今の値で入り SET には入らないので、通すと、打ち直した先のキーを持つ別の行を黙って書き換えるか消す。元のキーで更新する形にもしない（打ち直しが黙って捨てられるため）。
  - 断る所は 2 つで、判定は `IsEditedKey` の 1 か所：保存用の組み立て（`MapperBaseCore` の `RememberApplied` → `RefuseEditedKey`。根・子・外した行・削除の印の行の全部が通る）と `ValidateSelf`（必須の枠に入れ、未入力のエラーが先。文は `EditModelMessages.StoredKeyEdited`）。`Validate` は削除の印の行を見ないので、組み立ての側は省けない。`Validate` の側を省くと、真を返した直後に組み立てが投げる。
  - 比べるのは覚えた保存先の値（`_storedValues`）と確定値。複合主キーは全部の列、`byte[]` は内容、ほかは `ConfirmedValueEquals`（大文字小文字だけ・時差だけの違いも断る）。主キーの列は生成側が `EditModelColumn.IsPrimaryKey` で知らせる。
- 画面に出ていた文字列へ打ち直せば、保存済みのキーそのものへ戻す。`RememberStoredValues` が主キーの入力の文字列も覚え（`_storedKeyInputs`）、`AcceptBindingInput` が、正規化した入力とその文字列を正規化したものが同じなら（`FindStoredKeyInput`）、変換せずに確定値を保存済みの値へ・入力を覚えた文字列へ戻し、その欄のエラーを消す。入力の変換は端の空白を落とし、2 桁の年のように値を言い切れない表示もあるので、変換に任せると、固定長で空白の詰まったキーに一度触れただけで（グリッドの確定が同じ文字列を書き戻すだけでも）元へ戻せず、保存を断り続ける。`IsEditedKey` の側を緩めると、空白の落ちたキーで行を探す。
  - 当てないのは、主キーでない列・Added の行・読み込みと `RevertInput` の間。両方を正規化してから比べるので、`CustomizeInputNormalization` が空白を残す列では空白の違いも別のキーのまま。
- ガード：`GeneratedRuntime/EditModelOps` の表明 13（どの列の後でも、キーを打ち直すと断り、戻すと組み立てられる）・`table:EditModelScenarios` の行（`key-edited-to-another-row-refused`・`key-edited-root-and-grandchild-refused`・`key-edited-validate`・`key-edited-new-row-free`・`key-edited-after-insert-refused`・`key-edited-between-build-and-accept`・`key-edited-accept-changes-takes-new-base`）・`CodegenCaseTests` の行 `exec-edit-model-stored-values*`（手順 `edit-model-stored-key-edited`・`edit-model-stored-key-restored`）。mutation 実証済み。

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
  - 親は自分の読み込みの前に表へ登録する（親から子へ戻るグラフをそこで止める）。キーがまだ無い親（新しい行）は、実体の参照で別の表に登録する（`AddUnkeyedParent`）。登録しないと、親と子を両方向につないだ新しい実体の読み込みがスタックを使い切ってプロセスごと落ちる。
  - 親の EditModel は表示用で、子の `ApplyToEntity` は実体の親参照に触らない（親の編集は親の Repository でだけ保存する）。子の `HasChanges` に親の編集は数えない。
- ガード：`table:EditModelScenarios` の em-parent の行（`parent-shared-within-one-load`・`parent-shared-by-key-across-instances`・`parent-not-loaded-is-null`・`parent-separate-loads-are-not-shared`・`parent-nested-load-shares-each-level`・`parent-shared-with-explicit-context`・`parent-exception-leaves-nothing`・`parent-equal-values-of-different-key-columns-not-shared`・`parent-same-key-column-shared`・`parent-child-save-does-not-write-parent`・キーの無い親の `parent-unkeyed-*`）・`CodegenCaseTests` の行 `code-navigation-entity-editmodel-mapper-graph`（`CompleteLoad` の署名と、子の一覧・親へ context を渡す呼び出し）・`code-editmodel-parent-key-by-primary-key`（主キーへの 2 本の関係と一意な列への関係の 3 本とも主キーの名前で引き、主キーが 1 列でない親は関係の列で引く）。mutation 実証済み（表を引かない・表を呼び出しをまたいで静的に共有する・表のキーから鍵の列の名前を外す・主キーでなく関係の列を選ぶ、の各回で赤）。

### 自己参照の輪と親の親

- EditModel は木に保ち、行を自分の下に持つ形を作らせない。歩き（検証・変更の判定・組み立て・受け入れ）は訪問済みの集合を持たない。
  - 読み込み：`EditModelLoadContext` が、今読んでいる行までの道の実体を参照で持つ（`Enter`・`Leave`。例外でも `finally` で外す）。道の上の実体は子として読まない（一覧は `CreateEditModels`・1 対 1 は `LoadChildEditModel`）。列の値は変えない。道の外で 2 か所に入った同じ実体は 2 回読む。
  - 親参照の下では道を新しく始める（`StartAnew`・`ReturnTo`）。親は表示用で、親の下の子の一覧に読んでいる行が居るのは普通の形なので、道を続けると親の子の一覧から行が欠ける。
  - 入れる手：コレクションの `InsertItem`・`SetItem`・範囲の挿入（入れる前に全部）・一覧ごとの代入（`SetChildren`。古い一覧を放す前）・1 対 1 の代入（`SetChild`）が `RefuseRowAbove` を通す。入れる行の下に、入れ先の行が居れば `InvalidOperationException`。
  - 下とみなすのは、一覧の要素・`Remove` で外してまだ保存していない行・1 対 1 の子・利用者の partial が `RegisterExtraChildren` で足した子。外した行も保存用の組み立てが歩くので、外すと上下の入れ替えで輪ができる。
  - 近道：入れ先がどの一覧・どの 1 対 1 の子にも入ったことが無ければ（`_everHeld` が偽）下を辿らない。足した子（`AddChild`・`AddChildren`）は入った印を残さないので、足した子を 1 度でも登録したプロセスでは近道を使わない（`_extraChildrenInUse`）。
  - 足した子の登録（`RegisterExtraChildren`）は、行をほかの行の下へ入れるときに、生成の子の登録より先に呼ばれうる。つながりの入れ先は `AddLink` の 1 か所で決め、生成の登録が済むまでは `_extraChildLinks` に控え、済んだ後は `_childLinks` へ直に足す。登録の途中で利用者のコードが自分の子を読むと、その時点で合流する。`_childLinks` を差し替えて登録を受けると、途中で読んだ行の子が全部つながりから落ち、子の変更が黙って保存されない。
  - 断る前に何も変えない。先に `Remove` した行は削除待ちのままなので、例外の文が、戻し方と外部キーでの移し方を書く。
- 親の親：1 回の読み込みで共有した親の EditModel へ、別の実体が届いたとき、実体ごとに 1 回（`BeginFill`）、生成の `FillParents` が、まだ null の親参照だけを、外部キーが親のキーと合うときに補う（`ForeignKeyMatches`）。列の値・親の子の一覧は最初の実体のまま。生成の `CompleteLoad` は、親を読んでいる途中で補われた親参照を null で上書きしない（`?? editModel.{親参照}`）。
- 壊すと：輪を持つ EditModel の歩きがスタックを使い切ってプロセスごと落ちる（例外にならないので、利用者は捕まえられない）。補いを外すと、親の親の有無が行の並び順で変わり、外部キーを比べないと外部キーの違う古い親の親を出す。
- 守っていない形：バッキングフィールドへ直に足した行、自分の上の行を足した子として返す partial、同じ一覧のインスタンスを 2 つの行に持たせる代入。
- ガード：`table:EditModelScenarios` の em-ring の行（`load-ring-*`・`load-shared-row-not-ring`・`load-parent-returns-to-root`・`ring-*`）と em-parent の行（`parent-grandparent-*`・`parent-children-stay-first`）、`CodegenCaseTests` の行 `exec-edit-model-rings*`（1 対 1 の子・足した子・2 本の外部キー・実装先ごとの往復）。mutation 実証済み（入れる口 5 つの断り・手放す前の順・近道・外した行・足した子の登録 2 種・つながりの入れ先と合流・読み込みの道の出入り・補いの条件）。

### 表示用の変換

- Mapper の `CreateDisplayEntity`・`CreateDisplayEntities` は、EditModel を親参照つきの新しい Entity へ変換する。保存の変換（`ApplyToEntity`・`CreateEntity`）と共有するのは列の写し `ApplyColumns`（列と RowState）だけで、保存の変換は親参照を書かず、表示用の変換は保存の組み立ての記録（`BuiltRow`）を置き換えない。
  - 親参照は、EditModel が親の EditModel を持ち、外部キーが親のキーと合うとき（`ForeignKeyMatches`＝`IncludeKeys.Normalize` で比べる）だけ書き、それ以外は null。親の側は `CreateDisplayParentEntity` で子を組まずに上へだけ辿り、子の方向はグラフ保存が辿る子（`IsGraphSaveChild`）だけを辿る。外部キーか親の側の列が EditModel に載らない関係（`NavigationInfo.ForeignKeyOnEditModels` が偽）は書かない。
  - 共有の表は **呼び出しの引数の `DisplayEntityContext` だけが持つ**（静的な場所に置かない）。同じインスタンスか、新しい行でなければ（型・鍵の列の名前・`IncludeKeys.Normalize` したキー）が同じ行は 1 つの Entity になる。鍵は主キーが 1 列のときだけ（`DisplayKey`）。Entity は辿る前に表へ登録する（循環をそこで止める）。
  - 同じキーのインスタンスが 2 つあれば、列と親参照は、変換する行（根と、その下のグラフ保存が辿る子の全段）を、親参照としてだけ持つ写しより先に採る。どちらに先に着いても同じ答えにするため、変換の前に全部の行を context へ控え（`AddRow`。渡された列挙を回すのは 1 回）、親参照は控えた行を鍵で引く（`FindRow`）。一覧から外す行は控えず、新しい行は鍵で引かせない。行どうし・親参照どうしは先に変換した方
  - 子はまだ組まれていなければ子を求めて来た EditModel から組む（`BeginChildren`）。インスタンスで見つかった分岐と鍵で見つかった分岐の両方で子を組む。片方を外すと、先に親として組んだ行を後で行として変換したとき子が空のまま残る。
  - 一覧の変換は削除の印の行と捨てる新しい行を外す。単独で渡した根は削除の印でも変換する。
- 壊すと：保存の変換が親参照を書くと親の編集が子の保存で黙って書かれ、表を静的に置くと別々の変換が Entity を共有し、外部キーを比べないと外部キーを編集した行に古い親を出す。行を先に採らないと、自己参照の一覧で部下より後ろに並ぶ上司の行が、編集前の値で親の無い Entity になる。
- ガード：`table:EditModelScenarios` の em-display の行（`display-self-reference-*`・`display-parent-first-then-row-same-instance`・`display-parent-first-then-row-same-key`・`display-shared-by-key-first-wins`・`display-parent-null-when-foreign-key-edited`・`display-removed-rows-left-out`・`display-added-parents-shared-by-instance-only`・`display-does-not-replace-save-build` ほか）と em-parent の行 `parent-child-save-does-not-write-parent`・`CodegenCaseTests` の行 `exec-mapper-display-entity-key-shapes*`（幅の違う整数・バイナリのキー・木の外から木の節を指す親参照を値オブジェクトの有無で）・`code-mapper-display-entity-foreign-key-not-on-edit-model`・`compile-full-*`（Repository の契約の無い EditModel と Mapper のコンパイル）。mutation 実証済み（鍵の共有を外す・鍵で登録しない・鍵を正規化しない・鍵の分岐で子を組まない・インスタンスの分岐で子を組まない・外部キーを比べない・外部キーを正規化しない・親で子を組む・削除の印を外さない・新しい行を鍵で共有する・保存の変換で親参照を書く、の各回で赤）。

### 行の編集の打ち切り

- 行の編集（`IEditableObject`）の印は `EditModelBaseCore` の `_editing` で、読み取り専用の `IsEditing` で公開する。印を書くのは `BeginEdit`・`EndEdit`・`CancelEdit` と内部の `AbandonRowEdit()` だけ（setter は持たない）。
  - 変わったときだけ `PropertyChanged`（`IsEditing`）を上げる。3 つのメソッドは、印をコアの前に書き（フックの中からの `BeginEdit` を空振りにする再入のガード）、通知はコアの後の `finally` で上げる。`BeginEdit` の通知を写しの前に上げると通知で変えた値が写しに入って `CancelEdit` で戻らず、`CancelEdit` の通知を復元の前に上げると、受け手は印が下りたのに編集中の値を見る。`finally` なので、フックが投げても印と通知が食い違わない。
  - `AbandonRowEdit()` は編集中のときだけ印を下ろして通知する（読み込み・受け入れのたびに通知を出さない）。
- 写し（確定値と RowState）を古くする入口は、値を戻さずに行の編集を打ち切る：Mapper の読み込み（`ApplyToEditModel` の先頭の明示の `AbandonRowEdit()`）・書いた行の `AcceptSaved`（読み戻し `ReadBackSaved` の先頭）・`AcceptChanges`（先頭）・削除を保存した根と 1 対 1 の子の `SettleSavedDeletion`（先頭）・保存した削除を取り消した行の `AcceptSaved` が部分木を Added にする `MarkSubtreeAdded`（先頭）と、その下の削除の印のある行を捨てる新しい行にする `MarkDescendantAdded` の印のある腕（先頭）。どれも打ち切ってから状態を変える（`AcceptChanges` と同じ順）。子を受け入れる `AcceptChanges` は、単一の子（`ChildLink.ForSingle`）とコレクション（`EditModelCollection.AcceptChanges`）が子の `AcceptChanges` を呼ぶので、子は自分で打ち切る。打ち切らないと、後から届く `CancelEdit` が読み込んだ値・受け入れた状態を古い写しへ戻す（`AcceptChanges` の後の `CancelEdit` が受け入れを取り消していた）。削除を取り消した行では、取り消しが Added を写しの Unchanged・Removed へ戻し、保存が消した行を次の保存が挿入しない（親の削除の下の印のある行は、捨てる新しい行の印が消えて Removed の削除になる）。
- 行が `EditModelCollection` を出る入口も打ち切る：`RemoveItem`（取り外した行）・`SetItem`（置き換えられた行）・`ClearItems`（今ある全部の行）が、削除追跡より前に `AbandonRowEdit()` を呼ぶ。DataGrid や CollectionView は編集中の行を取り外した後でその行の `CancelEdit` を呼ぶので、打ち切らないと取り消しが削除の印（追跡に載せた RowState）を写しの状態（Unchanged・Added）へ戻し、取り外した行が保存で消えずに残るか、新しい行が保存の組み立てに戻る。
- 打ち切らない入口と理由：
  - `ExecuteLoad`・`BeginLoad`：`CancelEditCore` 自身が `BeginLoad` の中で写しを戻すので、ここで打ち切ると取り消しが壊れる。Mapper の読み込みは自分で先に打ち切る。
  - `MarkUnchanged` の直呼び・`MarkAdded`・`MarkRemoved`・`MarkUpdated`・`RowState` の setter：状態の素の操作で、行の編集の中で呼べば編集の一部（取り消しで戻るのが `IEditableObject` の意味）。受け入れの意味は呼ぶ側（`AcceptChanges`・`AcceptSaved`）が持つ。
  - フックが飛ばした行（削除も）の `AcceptSaved`・子を受け入れない `AcceptChanges(false)` の子：状態を変えないので写しは古くならない。
  - `AcceptRemoved` 自身・`ClearItems` が追跡の行を元の状態へ戻す手・削除確定行がコレクションを出る受け入れ：もうコレクションの外の行で、取り外した時点で打ち切ってある。`AcceptRemoved` が追跡の行を Added にするのは `MarkSubtreeAdded` を通るので、取り外した後に始めた行の編集（コレクションの外の行でも `BeginEdit` は呼べる）はそこで打ち切る。
  - `RevertInput`：入力文字列だけを作り直し、写しが持つ確定値と RowState は変わらない。
- ガード：`table:EditModelScenarios` の em-row-edit の行（`begin`・`begin-twice`・`end`・`end-without-begin`・`cancel`・`cancel-without-begin`・`load-abandons`・`load-without-edit`・`restart-after-load`・`accept-saved-abandons`・`accept-saved-skipped-keeps`・`accept-saved-without-edit`・`accept-saved-abandons-child`・`accept-changes-abandons`・`accept-changes-abandons-updated-row`・`accept-changes-without-edit`・`restart-after-accept-changes`・`accept-changes-abandons-children`・`accept-changes-without-children-keeps`・`collection-accept-changes-abandons`・`begin-hook-throws`・`end-hook-throws`・`cancel-hook-throws`・`begin-notifies-after-snapshot`・`cancel-notifies-after-restore`・`remove-abandons-saved-row`・`remove-abandons-new-row`・`remove-without-edit`・`replace-abandons-replaced-row`・`clear-abandons`・`view-edit-item-remove`＝ListCollectionView の EditItem の後の Remove・削除の取り消しの受け入れの `undo-delete-root-abandons`・`undo-delete-root-without-edit`・`undo-delete-child-abandons`・`undo-delete-child-without-edit`・`undo-delete-set-aside-abandons`・`undo-delete-descendant-abandons`・`undo-delete-descendant-without-edit`＝受け入れの後の `CancelEdit` と次の保存の店の行まで見る）・`GeneratedRuntime/EditModelOps`（取り外しの手の後の CancelEdit を画面の意図のモデルと照らす）。mutation 実証済み（打ち切り 3 か所・削除の取り消しの 2 か所・取り外しの 3 か所・通知・変化の判定・通知の位置・`finally`・単一の子の伝搬を 1 か所ずつ外す各回で赤）。
