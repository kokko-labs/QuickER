# QuickER.Runtime

生成コードのランタイム（スキーマに依存しない固定コード）のうち、方言に依らない共通の規則を書く。
ADO の 2 方言が共有する `EntitySaveMetadata` の規則もここに置く。
方言ごとの細部は各ランタイムの CLAUDE.md に分ける。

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

このファイルは索引で、フォルダのファイルを読むと自動で読まれる。詳細のファイル（`CLAUDE.話題.md`）は自動では読まれないので、触る前に下の表の先を読む。

## 読む順（作業 → 読むファイル）

- 保存の SQL（INSERT・UPDATE・DELETE とその WHERE）・版と競合・Save フック・一括挿入・トランザクションの失敗・届かない失敗の分類・重複の事前チェック・接続を指定した行の読み書き（`ILocalRowStore`）を直す：`src/QuickER.Runtime/CLAUDE.crud.md` → グラフ保存は `src/QuickER.Runtime/CLAUDE.graph-save.md`、識別子の引用は `src/QuickER.Runtime/CLAUDE.expressions.md`、除外した無制限バイナリ列は `src/QuickER.Runtime/CLAUDE.binary-columns.md`、書き込みから外す計算列・採番列は `src/QuickER.CodeGen.CSharp/CLAUDE.md`「DB が値を作る列の書き込み除外」
- グラフ取得（Include）・グラフ保存・カスケード削除を直す：`src/QuickER.Runtime/CLAUDE.graph-save.md` → 保存の後の受け入れ（`AcceptSaved`）は `src/QuickER.Runtime/CLAUDE.accept-saved.md`、保存の SQL は `src/QuickER.Runtime/CLAUDE.crud.md`
- EditModel・Mapper・行の編集・一意性の検証・参照チェックを直す：`src/QuickER.Runtime/CLAUDE.edit-model.md` → 値オブジェクトの入力は `src/QuickER.Runtime/CLAUDE.value-objects.md`、行の状態（`RowState`・削除の印・外した行）は `src/QuickER.Runtime/CLAUDE.row-state.md`、保存の後の受け入れは `src/QuickER.Runtime/CLAUDE.accept-saved.md`、除外した無制限バイナリ列の扱いは `src/QuickER.Runtime/CLAUDE.binary-columns.md`
- 条件式・並び替えの SQL への翻訳を直す：`src/QuickER.Runtime/CLAUDE.expressions.md` → 文字列一致の翻訳の判定は `src/QuickER.Runtime/CLAUDE.extension-shims.md`、方言の側は `src/QuickER.Runtime.SqlServer/CLAUDE.md` と `src/QuickER.Runtime.Sqlite/CLAUDE.md`、EF Core 版は `src/QuickER.Runtime.EntityFrameworkCore/CLAUDE.md`
- 生 SQL の束縛・無制限バイナリ列・Stream アクセサ・ドライバが返した値の型変換を直す：`src/QuickER.Runtime/CLAUDE.binary-columns.md` → Save フックの blob の書き込みは `src/QuickER.Runtime/CLAUDE.graph-save.md`、保存の後の受け入れは `src/QuickER.Runtime/CLAUDE.accept-saved.md`
- 値オブジェクトの生成・検証・型独自の入力を直す：`src/QuickER.Runtime/CLAUDE.value-objects.md` → 基底と生成側の分け方は `src/QuickER.Runtime/CLAUDE.extension-shims.md`、外から来た値の型変換は `src/QuickER.Runtime/CLAUDE.binary-columns.md`
- 拡張面（`*Core` と生成 partial）・Repository の契約シム・パッケージの依存と公開 API 面を変える：`src/QuickER.Runtime/CLAUDE.extension-shims.md`
- どの変更でも、実装先のフォルダの CLAUDE.md（上の「ランタイムの CLAUDE.md 一覧」）と、確かめるテストの `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`

## 設計判断と不変条件の索引

各行は「何を守るか：壊すと何が起きるか。→ 詳細の場所」。ガードは詳細の側に書く。

### 生成コードの汎用性
- **生成する C# は CommunityToolkit などの UI フレームワークに依存させない**：WPF 以外でも使える設計のため。→ `src/QuickER.Runtime/CLAUDE.extension-shims.md`「生成コードの汎用性」

### BulkInsert の契約
- **`BulkInsertAsync` の契約は 4 実装で共通**（null 要素はスキップ・戻り値は実挿入数・空は接続を開かず 0・冒頭で取り消し確認・外部キーのとおりに書きナビゲーションを変えない・渡した順に入れる）：実装先ごとに挙動が割れる。→ `src/QuickER.Runtime/CLAUDE.crud.md`「BulkInsert の契約」

### EditModel のロード意味論と検証経路
- **EditModel は確定値が正本で `BindingXxx` はその表示投影。エラーは 2 ストア（入力系と重複）で、どちらもチェックごとの枠に分ける（入力は変換・必須・OnValidate）**：入力文字列から再パースすると秒未満や Kind が落ち、片方の解消が他方の所見を消して不正入力が保存される（OnValidate の外しが変換・必須のエラーを消すなど）。→ `src/QuickER.Runtime/CLAUDE.edit-model.md`「EditModel のロード意味論と検証経路」

#### 確定値が正本
- **行編集のキャンセル（`CancelEdit`）は確定値を正本にして戻し、入力文字列は確定値から導出し直す（バインディング文字列を戻してセッターに再パースさせない）**：再パースは秒未満や `Kind` を落とし、RowState は Unchanged のままなので劣化値が黙って保存され得る。→ `src/QuickER.Runtime/CLAUDE.edit-model.md`「確定値が正本」
- **確定値が変わったかの比べ方は `ConfirmedValueEquals` の 1 か所だけが持ち、`DateTimeOffset` は時差まで比べる**：素の等値は瞬間だけを比べるので、時差だけの編集が黙って捨てられる。→ `src/QuickER.Runtime/CLAUDE.edit-model.md`「確定値が正本」

#### カスケード子と削除行
- **削除追跡に載せるのは保存先に行がある行だけで、新しい行（`IsAdded`）と、足して削除の印を付けた行（`IsDiscardedNewRow`）は載せない**：足して印を付けた行を載せると、保存の受け入れの後に同じインスタンスを戻したとき、利用者が捨てた行を挿入する。→ `src/QuickER.Runtime/CLAUDE.edit-model.md`「カスケード子と削除行」

#### 行の状態
- **EditModel の `RowState` は 5 つの控え（店の行・消す印・変えた印・外してある印・店での親と違う印）から計算し、控えを書くのは `MoveTo` の 1 か所だけにする。一覧から外してある行では、状態を言い切る口（`MarkAdded`・`MarkUnchanged`・`MarkRemoved`・同じ代入）は何もせず、保存が消した行は、入れ直すか `MarkAdded` を呼ぶまで Removed のままにする。保存用に組み立てていない削除の受け入れは断る**：状態を 1 つの値で上書きすると、消したはずの行が店に残るか、画面に戻した行を次の保存が黙って消す。→ `src/QuickER.Runtime/CLAUDE.row-state.md`「行の状態の控え（RowFacts）」
- **上の行と一緒に店から消えた行は、上の行が戻るまで、どの一覧に見えていても Removed と読む**：Added にすると、明細だけを見せる一覧の保存が、消した行を店へ戻すか、親の無い行の挿入で失敗する。→ `src/QuickER.Runtime/CLAUDE.row-state.md`「上の行と一緒に消えた行」
- **保存しない親（捨てた新しい行・消えた行）の下に居る行は、店に在れば店での親の一覧に引き取らせてその保存で消し、店に無ければ親が戻るまで挿入しない。決めるのは `SettleWaitingRows` の 1 か所**：引き取らせないと、画面から消した行が店に残り、挿入すると、明細だけを見せる一覧の保存が親の無い行を書く。→ `src/QuickER.Runtime/CLAUDE.row-state.md`「捨てた親の下の行」

#### 店での親
- **行は店の行がどの親の下にあるかを覚え、違う親の下に居れば Updated と読む。書くのは、親と一緒の読み込み・親の下で組み立てた保存の受け入れ・店のとおりだという言い切りだけ**：画面で移しただけで書くと、外部キーを直し忘れた移動が断られずに捨てられる。→ `src/QuickER.Runtime/CLAUDE.row-state.md`「店での親」

#### 別の親への移動
- **外した行を別の親の下へ入れたら、元の追跡を断りの検査の後に解いて移動として保存し（足してから外す順も同じ）、店での親と違う親の下に居る行は Updated と読む。親を持たない一覧へ入れただけでは追跡を解かない**：解かないと、画面に見えている行を次の保存が消し、Updated にしないと、外部キーを直し忘れた移動が何も知らされずに保存されない。→ `src/QuickER.Runtime/CLAUDE.edit-model.md`「別の親への移動」

#### 保存済みの行の主キー
- **保存済みの行の主キーの打ち直しは、保存用の組み立てと `Validate` が同じ判定（`IsEditedKey`）で書く前に断り、画面に出ていた文字列へ打ち直せば、変換せずに保存済みのキーそのものへ戻す**：主キーは WHERE に入り SET に入らないので、通すと別の行を黙って書き換えるか消す。変換に任せると、空白の詰まった固定長のキーに触れただけで保存を断り続ける。→ `src/QuickER.Runtime/CLAUDE.edit-model.md`「保存済みの行の主キー」

#### エラーは 2 ストア・チェックごとに分離
- **EditModel のエラーは入力エラーと重複エラーの 2 ストアに分け、ストア内もチェックごとの枠に分けて、各チェックは自分が付けたエラーだけを付け外しする（例外は、変換に成功して確定値が null でないときのセッターによる必須の枠の外し、入力の作り直しとロードの一括クリア、確定値の変更による DB 照合の枠の取り下げ）**：重複の解消後の再検証が変換エラーを巻き添えで消すと、不正入力が画面に残ったまま `Validate` が true になり、旧確定値が黙って保存される。→ `src/QuickER.Runtime/CLAUDE.edit-model.md`「エラーは 2 ストア・チェックごとに分離」

#### コレクション内の重複の比較子
- **EditModel のコレクション内の重複の比べ方は全体の既定 `ValueComparer` と EditModel の `GetUniquenessValueComparer` で差し替え、組の比較子は列ごとに同じ比較子で `Equals` と `GetHashCode` を求める（既定は序数のまま）**：片方だけを比較子にすると、比較子の下で等しい値が別の組に入って重複を見逃す。→ `src/QuickER.Runtime/CLAUDE.edit-model.md`「コレクション内の重複の比較子」

#### 生成 ValidateUniquenessAsync
- **生成 `ValidateUniquenessAsync` は EditModel の全列を Entity へ写し、値を運べない列（未入力の値型の列と EditModel に載らない列）は `uncheckedPropertyNames` で渡してその列を名指しする違反を捨てる**：構成列と主キーだけを写すと、カスタムチェックが残りの列を既定値で判定する。→ `src/QuickER.Runtime/CLAUDE.edit-model.md`「生成 ValidateUniquenessAsync」

#### 保存先の値と参照チェック・一括の一意性検証
- **EditModel の参照チェックは保存先の行の値（読み込み・`AcceptSaved` の読み戻し・`AcceptChanges` で覚え、削除を保存すると忘れる）で Entity を組み、挿入する行は照会しない。コレクションの一括の一意性検証は、終わった後の削除の印の無い全行が確かめられたときだけ `Unique` を返す**：確定値で組むとキーを編集した行が保存先に無い値で照会して参照を見逃し、照会の間に足した・編集した行を数えないと確かめずに保存へ進む。→ `src/QuickER.Runtime/CLAUDE.edit-model.md`「保存先の値と参照チェック・一括の一意性検証」

#### 列テーブルと基底ループ
- **EditModel の Mapper の外枠は基底のテンプレートメソッドにし、生成側に任せる abstract は `LoadColumns` / `CompleteLoad` の 2 つだけにする（2 つを 1 本にまとめない）**：`RevertInput` と `ClearDuplicateErrors` が列コピーと子ロードの間に挟まる順序を保つため。→ `src/QuickER.Runtime/CLAUDE.edit-model.md`「列テーブルと基底ループ」

#### 画面専用の項目と setter の助け
- **EditModel の画面専用の項目（`CollectViewOnlyColumns`）は必須・`RevertInput`・行の編集・重複のエラーに加わり、Mapper の読み込みと保存の読み戻し・保存先の値・Updated への昇格には加わらない。setter の助けは生成の setter と同じ値・エラー・メッセージを作る**：読み込みが項目を戻すと別の行を読むたびに画面の入力とエラーが消え、昇格に数えると項目を書いただけで要らない保存が走る。→ `src/QuickER.Runtime/CLAUDE.edit-model.md`「画面専用の項目と setter の助け」

#### そのほかのロード規則
- **バイナリ列のロードは防御的コピーにする（`byte[]` は `Clone()`、値オブジェクトの列は `CopyValue()`）**：確定値を直接代入するので、Entity と配列を共有しないようにするため。→ `src/QuickER.Runtime/CLAUDE.edit-model.md`「そのほかのロード規則」

#### 親参照の EditModel
- **EditModel の親参照の共有の表は呼び出しの引数の `EditModelLoadContext` だけが持ち（静的な場所に置かない）、親は主キーが 1 列なら主キーで鍵の列の名前ごと引き、子の保存は親を書かない**：静的に置くと例外で終わった読み込みの表が次の読み込みへ残り、別々の読み込みが同じ親の EditModel を共有する。鍵の列の名前を外すと、違う列の値が偶然等しい別の親が 1 つの EditModel になる。→ `src/QuickER.Runtime/CLAUDE.edit-model.md`「親参照の EditModel」

#### 自己参照の輪と親の親
- **EditModel は木に保つ：読み込みは今読んでいる道の上の実体を子として読まず、行を入れる口は全部 `RefuseRowAbove` で自分の下へ入れる手（外して未保存の行・足した子を通る形も）を断る。共有した親には、まだ null の親参照だけを外部キーが合うときに補う**：輪ができると検証・組み立て・受け入れがスタックを使い切ってプロセスごと落ち、補わないと 2 段以上の Include の親の親が行の並び順で欠ける。→ `src/QuickER.Runtime/CLAUDE.edit-model.md`「自己参照の輪と親の親」

#### 表示用の変換
- **Mapper の表示用の変換（`CreateDisplayEntity`）は、外部キーが親のキーと合う親参照だけを書き、共有の表は引数の `DisplayEntityContext` だけが持ち、同じキーなら変換する行を親参照の写しより先に採り、子はインスタンスと鍵のどちらで見つかった行にも組む。保存の変換と共有するのは列の写し `ApplyColumns` だけ**：保存の変換が親参照を書くと親の編集が子の保存で書かれ、外部キーを比べないと編集した行に古い親が出て、写しを先に採ると自己参照の一覧が並び順で変わり、片方の分岐で子を組まないと先に親として組んだ行の子が空になる。→ `src/QuickER.Runtime/CLAUDE.edit-model.md`「表示用の変換」

#### 行の編集の打ち切り
- **行の編集（IEditableObject）の写しを古くする入口（Mapper の読み込み・書いた行と削除を取り消した行の `AcceptSaved`・`AcceptChanges`・コレクションからの取り外し）は値を戻さずに行の編集を打ち切り、印は読み取り専用の `IsEditing` で、変わったときだけ手の後に通知する**：打ち切らないと、後から届く `CancelEdit` が読み込んだ値・受け入れた状態・削除の印を写しへ戻す。`BeginLoad` で打ち切ると取り消しが壊れる。→ `src/QuickER.Runtime/CLAUDE.edit-model.md`「行の編集の打ち切り」

### rowversion による楽観排他
- **rowversion の有無がそのまま楽観排他のポリシー。`ConcurrencyMode` の未定義値は入口で fail-fast、「行なし」と「版が古い」は実在確認で区別**：未定義値が黙って強制上書きになる。→ `src/QuickER.Runtime/CLAUDE.crud.md`「rowversion による楽観排他」

### Save フック
- **Save フックはグラフ保存の 2 形態だけで発火し、操作の一覧と Before は、どの実装先も最初の行を書く前に `GraphSaveOperations.AskAsync` で済ませる。Before の `Skip` はその 1 件だけを飛ばし、After は全部の行を書いた後に書いた順でまとめて呼ぶ（コミット前・同一トランザクション）。基底の型の登録も全部の表で呼ぶ**：実装先ごとにたどるか、書き込みと交互に呼ぶと、フックが直した値が失われ、答えが実装先で割れる。→ `src/QuickER.Runtime/CLAUDE.crud.md`「Save フック」
- **After が書き終えた行の値を直したら、コミットの前に変わった列だけをもう 1 度書く（フックは呼び直さない・行が無ければ NotFound で全体を失敗させる・版は自分の返した版から進んだときだけ採る）。除外した無制限バイナリ列に入れた値は断る**：書かないか断らないと、直した値が Unchanged になって失われる。版をいつも採ると、フックの生 SQL の変更を次の保存が黙って上書きする。→ `src/QuickER.Runtime/CLAUDE.crud.md`「Save フック」
- **QuickER 版は、削除する行の有無と版を最初の行を書く前に（Before の後に）読み、自分の削除が動かしたトリガーを競合にしない**：読まないと、正しい保存が他者との競合として断られる。→ `src/QuickER.Runtime/CLAUDE.crud.md`「Save フック」
- **Save フックが飛ばした操作は `SaveHookSession.InvokeBeforeAsync` の 1 か所で記録して `SaveResult.Skipped` に返し、全件必須（`SaveOptions.RequireAllOperations`）はそこで `SaveOperationRejectedException` にして断る（リモートは 422）。全件必須の行の無い削除はどの実装先も NotFound の競合**：実装先ごとに記録すると飛ばした操作の報告が割れ、断る所を写すと 1 実装先だけが飛ばしたまま書き続けて全件必須の保存が部分的に残る。→ `src/QuickER.Runtime/CLAUDE.crud.md`「Save フック」

### グラフ取得（IncludeGraph）
- **IncludeGraph の Include ツリーは「1 ナビゲーション 1 ノード」。`AddIncludeNodes` はディープコピーで取り込む**：重複ノードが先行の孫を消し、共有ツリーが以後の全クエリを汚染する。→ `src/QuickER.Runtime/CLAUDE.graph-save.md`「グラフ取得（IncludeGraph）」

### 拡張シム層
- **拡張シム層：実装は `*Core`（partial にしない）、利用者の拡張面は現行名の生成 partial。パッケージ参照モードでも拡張面は生成側に出す**：モード切替で利用者の拡張コードが書き直しになる。→ `src/QuickER.Runtime/CLAUDE.extension-shims.md`「拡張シム層」
- **文字列一致の翻訳判定は、インターフェイスマップとメソッドハンドルで引く（`IsAssignableFrom`＋名前一致にしない）**：自前の `Contains` が実行されないまま LIKE へ化ける。→ `src/QuickER.Runtime/CLAUDE.extension-shims.md`「拡張シム層」

#### 2 層構造
- **生成コードの基底は固定ランタイムの `*Core` と利用者が拡張する生成 partial の 2 層にし、拡張面はパッケージ参照モードでも必ず生成側に出す**：コンパイル済みパッケージのクラスへは partial を書けず、`UseRuntimePackages` の切り替えで利用者の拡張コードが書き直しになる。→ `src/QuickER.Runtime/CLAUDE.extension-shims.md`「2 層構造」

#### 値オブジェクトの鎖
- **値オブジェクトは全部が共通ルート `ValueObjectBase<TSelf, TValue>` を通る単一の鎖（ルート 1 本＋系統別 6 本）にし、マーカー `IValueObject` を実装するのはルートだけにする**：ルートへ足したメンバーが値の形に依らず全部の値オブジェクトへ届く。→ `src/QuickER.Runtime/CLAUDE.extension-shims.md`「値オブジェクトの鎖」

#### 文字列一致の翻訳判定
- **文字列一致の翻訳判定はインターフェイスマップとメソッドハンドルで引き、`IsAssignableFrom`＋名前一致にしない**：利用者が値オブジェクトの partial へ書いた自前の `Contains` が、中身を一度も実行されないまま列の LIKE へ化ける。→ `src/QuickER.Runtime/CLAUDE.extension-shims.md`「文字列一致の翻訳判定」

#### Repository 契約シムと実装側
- **Repository 契約の拡張面（partial）へ足すメンバーは既定実装付きに限る**：本体のないメンバーは生成リポジトリ全部を壊す（QuickER はその実装を出さない）。→ `src/QuickER.Runtime/CLAUDE.extension-shims.md`「Repository 契約シムと実装側」

### 式の翻訳と NULL 補償
- **式の翻訳は NULL と値を C# の意味論に揃える（`IS [NOT] NULL` へ補償し、否定の補償は NULL 許容の列の順序の比較と大文字小文字を区別しない `Equals` にも掛ける・文字列一致の null のパターンは C# が評価する所だけで断る・SQL Server の `IsNullOrWhiteSpace` はバイナリの照合順序で比べる・値の側は `EvaluateValue` で束縛・列の側の値を変えうる数の変換は名指しの `NotSupportedException` で断り・符号だけの変換は `ColumnConversionsSql`・SQLite は整数の列の範囲の外の値を SQL の前に畳み、long を超える `ulong` を束縛しない）**：3 値論理で NULL 行が静かに脱落し、InMemory・EF Core と結果が割れる。変換を外すと `x.Qty == (int)ratio` が小数のまま、`(short)x.Id == -1` が違う行を返し、`(uint)x.Id` が負の値の行で、SQLite の `x.Id < (decimal)ulong.MaxValue` が 0 行で C# と割れる。→ `src/QuickER.Runtime/CLAUDE.expressions.md`「式の翻訳と NULL 補償」
- **ナビゲーションプロパティは列でないので翻訳不能として弾く。日付部品は宣言型が日付のときだけ変換する。文字列一致の null 引数は全バックエンドで `ArgumentNullException`**：存在しない列の SQL が実行時 DB エラーになる。→ `src/QuickER.Runtime/CLAUDE.expressions.md`「式の翻訳と NULL 補償」
- **式の翻訳は、SQL で走らせられないコードに答えを委ねる形（既定でない比較器の Contains・手書きの `operator !` と順序の演算子・値オブジェクトの `Equals` の上書き・カルチャの `StringComparison` の `Equals`・静的な型が `object` の辺を持つ参照の `==` など）を名指しで断る。生成の値オブジェクトの順序の演算子は null を最小とみなす順で訳し、大文字小文字を区別する `Equals` は `==` として訳す**：外すと比較器・利用者の演算子・カルチャの規則の意味を無視した IN・比較になり、エラーなしに C# と違う行を返す（受け手の判定を外すと全要素が飛んで黙って `1 = 0`）。値オブジェクトの順序を素の比較にすると NULL の行を 3 値で落とす。→ `src/QuickER.Runtime/CLAUDE.expressions.md`「式の翻訳と NULL 補償」
- **Contains を IN にするのは、答える Contains が既定の等値か読める比較器（`Comparer<T>.Default` は値そのものの順で比べる型だけ）で比べると分かる受け手（許可リスト・包みは中まで辿る）と `ICollection<T>` でない列だけで、System.Linq の演算子の結果・利用者のコードが答える Contains・`Queryable.Contains` を含むほかの型は名指しで断る**：外すと、利用者の型や比較器を包む型の Contains と、.NET が版で比べ方を変えうる演算子の結果が、黙って C# と違う行の IN になる。→ `src/QuickER.Runtime/CLAUDE.expressions.md`「式の翻訳と NULL 補償」
- **`OrderBy` は 4 つの実装先とも `ThenBy` と同じく並びを足し、QuickER 版は同じキーの 2 本目を SQL に出さない**：出すと、同じキーを 2 回並べる問い合わせを SQL Server が Msg 169 で断る。→ `src/QuickER.Runtime/CLAUDE.expressions.md`「式の翻訳と NULL 補償」

### 識別子の引用（生成ランタイム）
- **生成ランタイムの識別子は `QuoteIdentifier` / `QuoteTableName` で引用し、テーブル名は最初の `.` で分割して引用する（SQL Server の FOR JSON も同じヘルパーを通す。例外は EF Core 単独のスコープで、`ColumnList` は引用しない）**：テーブル名をまとめて引用すると、dbo 以外のスキーマの図で全 CRUD が実行時エラーになる。→ `src/QuickER.Runtime/CLAUDE.expressions.md`「識別子の引用（生成ランタイム）」

### 生 SQL バインダ
- **生 SQL の束縛は `RawSqlMapper.BindParameters` の 1 つで、IN 展開はトークンを 1 回で置き換え（Unicode の識別子の文字で境界）、展開の名前は既にある名前と重ならない前置きで作り、SQL Server では DateTime を datetime2・符号なし整数を bigint・null の `byte[]` を varbinary で束縛し、Oracle では `:名前` を名前で結ぶ**：境界が欠けると `@@ROWCOUNT`・`@idsMin`・`@状態名` を置換し、名前が重なると兄弟の展開・SQL の変数を上書きし、型を任せると DateTime が丸まり、Oracle は位置で結んで黙って違う行を返す。→ `src/QuickER.Runtime/CLAUDE.binary-columns.md`「生 SQL バインダ」
- **生 SQL の結果に同じ名前の列が 2 つあれば先の列を使い（綴りがちょうど同じ列を優先）、エンティティと射影で同じ規則にする**：割れると、同じ SQL の答えが読み方と方言で違う。→ `src/QuickER.Runtime/CLAUDE.binary-columns.md`「生 SQL バインダ」

### 無制限バイナリ列の除外
- **無制限バイナリ列の除外：INSERT は全列・SELECT / UPDATE は縮小列、除外列に値を残したままの更新は `InvalidOperationException`。列を名前で受ける書き込み（フックの `WriteBinaryColumnAsync` など）は `ExcludedColumnByPropertyName` で除外列だけから引く**：blob を黙って取りこぼす。除外列でない列を通すと、保存の UPDATE が書く列を生の文で書き換え、インメモリは版を進めずに値を変える。→ `src/QuickER.Runtime/CLAUDE.binary-columns.md`「無制限バイナリ列の除外」
- **Stream アクセサは `length` ちょうどのバイト数を要求し、`WithExactLength` 越しに読む**：SQL Server は宣言長を無視して全部保存し、SQLite は zeroblob の残りを 0 で埋めたままコミットする。→ `src/QuickER.Runtime/CLAUDE.binary-columns.md`「無制限バイナリ列の除外」

#### 判定と列集合
- **除外した無制限バイナリ列は INSERT / BulkInsert では全列に含め、通常の SELECT と UPDATE では外し、除外列に値（null でも空でもない）を残したままの更新は `InvalidOperationException` にする（EF Core の DbSet 経由には非適用）**：サイレントなデータ取りこぼしを防ぐ。→ `src/QuickER.Runtime/CLAUDE.binary-columns.md`「判定と列集合」

#### EditModel / Mapper
- **除外した無制限バイナリ列は EditModel で常時必須にせず（NOT NULL の列は新規行でだけ必須）、Mapper の `ApplyToEntity` は入力が非 null のときだけ代入する**：値オブジェクト有効 × NOT NULL の除外列で、通常フェッチ→通常列だけ編集→保存が必ず落ちる。→ `src/QuickER.Runtime/CLAUDE.binary-columns.md`「EditModel / Mapper」

#### 取得・実装先ごとの扱い
- **除外列の読み取りオプトイン `WithUnboundedBinary()` は Include と併用させず、終端で `InvalidOperationException` にする（両順序を検出）。EF Core は DbSet 経由では除外自体が非適用で全列を読み書きする**。→ `src/QuickER.Runtime/CLAUDE.binary-columns.md`「取得・実装先ごとの扱い」

#### Stream アクセサ
- **Stream アクセサの書き込みは Stream がちょうど `length` バイトを返すことを要求し、`WithExactLength` 越しに読む**：外すと SQL Server は `length` を無視して中身をすべて保存し、SQLite は残りを 0 で埋めたまま true でコミットする（どちらも例外にならない）。→ `src/QuickER.Runtime/CLAUDE.binary-columns.md`「Stream アクセサ」

### パッケージの依存集合と公開 API 面
- **ランタイム 7 csproj の依存集合は完全一致で固定し、公開 API 面は承認ファイルで固定する**：依存の追加・メンバー削除が利用者のコンパイル済みコードを黙って壊す。→ `src/QuickER.Runtime/CLAUDE.extension-shims.md`「パッケージの依存集合と公開 API 面」

### トランザクション失敗経路
- **トランザクションの失敗経路は `SqlTransactions.RollbackQuietlyAsync` だけを呼び、破棄は using で受けずに finally の `SqlTransactions.DisposeQuietlyAsync` を通す（EF Core の競合の巻き戻しも静かに）**：完了済みトランザクションへの Rollback や、網が切った接続の上の破棄の巻き戻しの例外が元の例外を置き換え、失敗原因が消えて届かない判定が偽になる。→ `src/QuickER.Runtime/CLAUDE.crud.md`「トランザクション失敗経路」

### 届かない失敗と結果の分からない書き込み
- **失敗が答えを得られなかったかの分類は `RemoteFailures.Classify` の 1 つで、届かない判定 `RemoteConnectivity.IsUnreachable` と変更系の操作の `WriteOutcomeUnknownException` の包みが同じ分類を読む。直結で包むのは SQL Server の QuickER 版と EF Core 版の、自動コミットの文か自分の COMMIT で答えの失われた書き込みだけ（接続を開く間・COMMIT の前・外のトランザクション・呼び出し元の取り消し・DB が答えた失敗は包まない）**：写しが割れると判定と包みが同じ失敗に違う答えを出し、包み漏らすとコミットしたかもしれない書き込みが再試行で 2 回書かれ、包みすぎると要らない読み直しを強いる。→ `src/QuickER.Runtime/CLAUDE.crud.md`「届かない失敗と結果の分からない書き込み」

### グラフ保存

#### 書く順
- **グラフ保存の書く順は `GraphSavePlan` の 1 つが、Before を全部聞いた後の操作の一覧から 3 つの決まり（値を作る行が先・値を手放す行が先・指されている値を消す行は後）で決め、値は保存先の値で読む。EF Core だけは文の順を SaveChanges が決める**：手元の値で読むか順を写すと、通せる順がある保存を断り、実装先ごとに結果が割れる。→ `src/QuickER.Runtime/CLAUDE.graph-save.md`「書く順」
- **利用者の変更が黙って失われる保存は、書く前の 3 か所（フックの前・Before を全部聞いた後・保存先の値を読んだ後）だけで断り、断る例外は docs の図の箱と 1 対 1 にする**：通すと、新しい行が連鎖で一緒に消えるか、変更が書かれないまま成功と答える。→ `src/QuickER.Runtime/CLAUDE.graph-save.md`「書く前に断る保存」

#### 保存の記録と確定
- **グラフ保存の件数・消した行・手元の状態と版は、文を流した所が行ごとに書く記録（`GraphSaveOperation.Outcome`・`Version`）だけから決め、確定はコミットの後の `Settle` 1 回で行う**：実装先ごとに数えるか手元の印を読み直すと、連鎖で先に消えた行の件数や、After が印を外した行の扱いが実装先で割れる。→ `src/QuickER.Runtime/CLAUDE.graph-save.md`「保存の記録と確定」

#### 外側のトランザクションの中の保存
- **外の `TransactionScope` に加わった保存は手元の行に戻す先を控え、外が巻き戻ったら、次に行を使う所が保存の前へ戻す（終わりの知らせでは行に触らず、走っている保存の行は途中で戻さない）**：戻さないと、DB に無い変更が手元では保存済みになり、次の保存が何も書かないか、新しい行を更新して競合になる。知らせの中で戻すと、別のスレッドが使っている行を書き換える。→ `src/QuickER.Runtime/CLAUDE.graph-save.md`「外側のトランザクションの中の保存」

#### 削除した子の外れ方
- **グラフ保存が成功したら削除した子は親のコレクションから外れる（`CascadeCollections.RemoveDeletedChildren`）。削除する行の下の新しい行には DELETE を送らない**：外れないと再保存で削除済みの子が残る。新しい行のキーで DELETE を送ると、同じキーの既存の行を消す。→ `src/QuickER.Runtime/CLAUDE.graph-save.md`「削除した子の外れ方」

#### グラフ保存の外の子
- **`cascade` が偽の子方向（グラフ保存の対象にしない子）は、4 実装先ともグラフ保存・`MarkAdded(includeChildren: true)`・根の削除が書かず消さず、子の `RowState` も変えず、Include では読む**：辿ると、利用者が保存の対象から外した子を親の保存が書き換え、根の削除が消す。→ `src/QuickER.Runtime/CLAUDE.graph-save.md`「グラフ保存の外の子」
- **グラフ保存の後始末は保存の前に控えた行だけを確定し、リモートの応答の値は送った行の実体へ、待つ間に変えていない列だけを書き戻す**：グラフを歩き直すと、保存の間に足した行を書かないまま変更なしにし、並べ替えた行へ別の行の値を書く。→ `src/QuickER.Runtime/CLAUDE.graph-save.md`「保存の間に変わったグラフ」

#### 整合の検査
- **外部キーとナビゲーションが食い違うグラフと、同じ行を 2 回書くグラフ（道の順に依らない）と、削除の印の子を外せないコレクションは `GraphConsistency.Check` で書く前に断る。保存済みの行の文字列の外部キーの綴りだけの違い（大文字小文字・末尾の空白）は断らず、書き換えない**：照合順序が受けた行を持つグラフが保存できない。実装先ごとに保存結果が割れる（下に変更のある形は、QuickER 版が主キーで失敗し EF Core 版が After のフックを道の数だけ鳴らしていた）。外せないコレクションを通すと、コミットの後に例外になる。→ `src/QuickER.Runtime/CLAUDE.graph-save.md`「整合の検査」

#### 自分の下に自分を持つ行
- **グラフ保存がカスケードの子をたどる所は `GraphSaveWalk` を通し、今たどっている道の上にある行だけを飛ばす（リモートの要求の本文も同じ判定で外す）**：直に再帰すると、自己参照の表の一覧を木に組んだグラフの保存がスタックを使い切ってプロセスごと落ち、訪問済みの集合で飛ばすと、クライアントとサーバーの行の数がずれて保存の応答を断る。→ `src/QuickER.Runtime/CLAUDE.graph-save.md`「自分の下に自分を持つ行」

#### AcceptSaved
- **EditModel は保存後の Entity の状態を 1 行ずつ見て `AcceptSaved` で受け入れ（`AcceptChanges()` は全部受け入れる別物）、受け入れが見る組み立ての記録は保存用の組み立てだけが置き換え、最後の組み立てでない Entity は断る。組み立ての後の編集・印・`Remove()` は受け入れが残し（入力は、変換した値が読み戻した値と違えば読み戻した値に負ける）、削除を保存した子を戻しても印の付いた子孫は挿入しない**：版が古いままの 2 回目の保存が偽の競合になり、飛ばした行まで確定する。表示用の組み立てが記録を置き換えると、保存した変更が受け入れられずに残り、断らないと根と子が違う組み立てを見る。後の変更を残さないと保存の間の編集が読み戻しで消えるか次の保存が同じ主キーを挿入し、子孫を Added にすると利用者が消した行を挿入する。→ `src/QuickER.Runtime/CLAUDE.accept-saved.md`「AcceptSaved」
- **受け入れは渡された保存に入った行だけを決着させ、組み立ての後に移した行は組み立てた場所の受け入れが、消した行はどの消し方でも `SettleSavedDeletion` の 1 か所が決着させる**：広げると、ほかの保存を待つ新しい行の削除の予定を忘れて行が店に残り、決着を外すと、店から消えた行が保存済みの状態へ戻るか、`MarkAdded()` で下の行が失われる。→ `src/QuickER.Runtime/CLAUDE.accept-saved.md`「AcceptSaved」

#### Save フックが無制限バイナリ列を書いたとき
- **Save フックが blob を書いたら、保存が書いた行のうちフックが blob を書いた行の版だけをコミット前に読み直しコミット後に反映する（文字列・`byte[]` のキーの型は書いた行を全部・`ExecuteSqlAsync` では立てない・変更のない行は読み直さない）**：読み直さないと次の保存が偽の競合になる。ほかの行まで読み直すと、フックが生 SQL で変えた行の変更を次の保存が黙って上書きする。→ `src/QuickER.Runtime/CLAUDE.graph-save.md`「Save フックが無制限バイナリ列を書いたとき」

### 重複と参照の事前チェック
- **重複の事前チェックの NULL の規則は方言の宣言（SQL Server は衝突・SQLite は衝突しない）を共有の照合へ渡す**：2 行目の NULL を見落とし、同期が断られた理由を見つけられず止まる。→ `src/QuickER.Runtime/CLAUDE.crud.md`「重複の事前チェックの NULL の規則」
- **重複と参照の事前チェックは、取得していない除外列の値を保存先から引いて補ってから比べる（重複のほうの EF Core は、全部の列を書くので補わない）**：空の値で比べて、重複と参照を見落とすか、空の値を持つ別の行を重複と答える。→ `src/QuickER.Runtime/CLAUDE.crud.md`「事前チェックと取得していない除外列」

### Include とカスケード削除のキー照合
- **Include とカスケード削除の CLR 側のキー照合は `IncludeKeys.Normalize` を通す**：型の違う主キーと外部キーで、ナビゲーションがエラーなしに空になり、子が消し残される。→ `src/QuickER.Runtime/CLAUDE.graph-save.md`「Include とカスケード削除のキー照合」
- **カスケードする一括削除は、条件に合った行のキーを始めに一時表へ取り、子孫も対象もその表で絞る**：文ごとに条件を評価し直すと、トリガーが条件の列を書き換えたとき、子孫だけが消えて親が残る。→ `src/QuickER.Runtime/CLAUDE.graph-save.md`「Include とカスケード削除のキー照合」

### 更新できる列が無い表の UPDATE
- **更新できる列が無い表の UPDATE は、キー列を自分自身へ代入する**：`UPDATE t SET WHERE` の構文エラーになる。→ `src/QuickER.Runtime/CLAUDE.crud.md`「更新できる列が無い表の UPDATE」
- **UPDATE の WHERE のキーと版は、SET の列のパラメータと重ならない名前（`EntitySaveMetadata` の定数の `@key_id`・`@original_row_version`）で束縛する**：重なると、キーでない列 `id`・`original_row_version` を持つ表の UPDATE を、SQL Server がパラメータ名の重複（Msg 134）で断る。→ `src/QuickER.Runtime/CLAUDE.crud.md`「更新できる列が無い表の UPDATE」

### ドライバが返した値の型変換
- **ドライバが返した値の型変換は `RawValueConverter.ConvertRaw` を通す（`Convert.ChangeType` 単独にしない）。外から来た値（`ConvertInput`）だけは整数の型へ小数部のある数を丸めずに断る**：`IConvertible` を実装しない型が SQLite で必ず `InvalidCastException` になる。外から来た `2.5` を丸めると、値オブジェクトの `TryCreateFrom` が黙って `2` を作る。別の値に読める文字列（`30:10:00`・`10.0.0.1/8`）はどちらも断り、時差の無い日時は、DB の値なら UTC とみなす。→ `src/QuickER.Runtime/CLAUDE.binary-columns.md`「ドライバが返した値の型変換」

### 接続を指定して行を読み書きする契約（ILocalRowStore）
- **`ILocalRowStore` はどの操作もトランザクションを始めも終わりもせず、呼び出し側が接続を開いて始め、同じ接続を全操作へ渡して自分で終える。署名はドライバの型を名指ししない（BCL の型と `EntityBaseCore` だけ）**：同期のエンジンが自分の接続とトランザクションの中で行を読み書きする、方言中立の口だから。→ `src/QuickER.Runtime/CLAUDE.crud.md`「接続を指定して行を読み書きする契約（ILocalRowStore）」

### 値オブジェクト
- **値オブジェクトの `Create` / 検証規則の本体は共有ルールクラスに 1 回だけ置き、リフレクション解決は `FlattenHierarchy` 必須**：外しても通るが高速経路が静かにフォールバックに落ちる。→ `src/QuickER.Runtime/CLAUDE.value-objects.md`「値オブジェクト」
- **値オブジェクトの型独自入力・空欄の引き取りは、基底 `TryCreateFrom` が `TSelf.` 経由で照会する。定義済みインスタンス（`[DeclaredInstance]`）はフックを消費しない別駅**：型名呼びがフックを迂回する。→ `src/QuickER.Runtime/CLAUDE.value-objects.md`「値オブジェクト」

#### Create / TryCreate / Validate
- **値オブジェクトの `Create` をリフレクションで名前解決する箇所は `BindingFlags.FlattenHierarchy` を付ける**：外してもビルドは通るが、`Wrap` は生値を素通しし、高速経路は静かに `SetColumnValue` フォールバックへ落ちる。→ `src/QuickER.Runtime/CLAUDE.value-objects.md`「Create / TryCreate / Validate」

#### 検証規則
- **値オブジェクトの検証規則の本体は Runtime の共有ルールクラス 4 つに 1 回だけ置き、型ごとの `ValidateCore` は共有ヘルパの呼び出しと `OnValidate` だけにする。共有後も成功経路の割り当てゼロを保つ**。→ `src/QuickER.Runtime/CLAUDE.value-objects.md`「検証規則」

#### 生値変換の型独自入力
- **生値変換の型独自入力は、基底の `TryCreateFrom` が `TSelf.` 経由で照会する**：型ごとの側の実装だけで受ける形にすると、型名での呼び出しが基底の継承メソッドへ静的束縛されて、フックが迂回される。→ `src/QuickER.Runtime/CLAUDE.value-objects.md`「生値変換の型独自入力」

#### 定義済みインスタンス（[DeclaredInstance]）
- **`[DeclaredInstance]` の走査中に null のフィールドを見たら、表をキャッシュせず null を返す**：`Create` で初期化する型の静的初期化中の走査が不完全な表を固定すると、以後その型の集合が永久に欠ける。→ `src/QuickER.Runtime/CLAUDE.value-objects.md`「定義済みインスタンス（[DeclaredInstance]）」

#### GuidKey の長さ検証
- **GuidKey 値オブジェクトには MaxLength を素通しし、列幅が正の値かつ 36 未満は生成時 Warning にする（Error にしない）**：MaxLength を無条件に null 化すると、長さ検証がスタック全体から消え、宣言幅超過が INSERT の切り詰めエラーで初めて露見する。→ `src/QuickER.Runtime/CLAUDE.value-objects.md`「GuidKey の長さ検証」
