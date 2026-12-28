# QuickER.Gui/ViewModels

MainViewModel と図の ViewModel の規則：文書の保存・外部変更検知、図の一括置換、Undo の追跡、選択候補の同期、一意制約・主キー・リレーションの GUI。
アプリ全体（配布・終了の連鎖・通知）は `src/QuickER.Gui/CLAUDE.md`。ドラッグなどのビヘイビアは `src/QuickER.Gui/Behaviors/CLAUDE.md`。

このファイルは索引で、フォルダのファイルを読むと自動で読まれる。詳細のファイル（`CLAUDE.話題.md`）は自動では読まれないので、触る前に下の表の先を読む。

## 読む順（作業 → 読むファイル）

- 開く・保存・自動保存・起動時の復元・外部変更の検知・確認の後で図へ当てる処理を直す：`src/QuickER.Gui/ViewModels/CLAUDE.documents.md` → 図ファイルの形式と読込の検査は `src/QuickER.Document/CLAUDE.md`、ドラッグの側は `src/QuickER.Gui/Behaviors/CLAUDE.md`、機能モジュールへ渡す図の世代は `src/QuickER.Extensibility/CLAUDE.md`
- 図の一括置換・Undo / Redo のコマンドと追跡・選択と検索・名前の置換・コンボボックスの候補・切れたクエリの参照の通知・方言切替の確認を直す：`src/QuickER.Gui/ViewModels/CLAUDE.editing.md` → クエリの参照の判定は `src/QuickER.CodeGen.CSharp/Queries/CLAUDE.references.md`、左のパネルの一覧は `src/QuickER.Gui/Views/CLAUDE.md`、名前の規則は `src/QuickER.Model/CLAUDE.md`
- 一意制約・主キーの順序・リレーション（列ペア・制約名・2 表の間の線）・キー標識を直す：`src/QuickER.Gui/ViewModels/CLAUDE.constraints.md` → モデルと制約名の規則は `src/QuickER.Model/CLAUDE.md`、行の選択と候補の順は `src/QuickER.Gui/ViewModels/CLAUDE.editing.md`「選択を当て直す順」
- 内蔵チャットのツール（`ErDiagramDynamicTools`）を直す：`src/QuickER.Mcp/CLAUDE.md`「個別ツールの規則」 → 1 回の呼び出しを 1 履歴で当てる側は `src/QuickER.Gui/ViewModels/CLAUDE.constraints.md`

## 設計判断と不変条件の索引

各行は「何を守るか：壊すと何が起きるか。→ 詳細の場所」。ガードは詳細の側に書く。

### 文書と外部変更検知
- **外部変更の内容変更の通知は照合を読み始めた順に届け、後から読み始めた照合が決着した後に届く古い照合の通知と、削除・リネームより前に読み始めた照合の通知は捨てる（判定と発火は `DocumentFileWatcher` の専用のロックの中で 1 つ）**：捨てないと古い内容の通知が最終の内容か削除の通知の後に届き、余分な再読込か古い内容についての確認が出る。読めなかった照合を決着に数えると、ほかのプロセスが共有なしで開いている間の外部変更が通知されない。→ `src/QuickER.Gui/ViewModels/CLAUDE.documents.md`「文書と外部変更検知」
- **文書の外部変更検知（クリーンは自動再読込・ダーティは確認）と、処理前のドラッグの打ち切り（開始時点へ復元）**：コミットすると自動再読込が確認ダイアログへ化け、素のリセットは履歴に無い変更を残す。→ `src/QuickER.Gui/ViewModels/CLAUDE.documents.md`「文書と外部変更検知」「外部変更の処理とドラッグの打ち切り」
- **読み込んだ図（開く・再読込・外部変更の自動再読込・起動時の復元）は、配置を持つ表を保存した位置と幅のまま戻し、配置の欠けた表だけを既存を動かさずに追記する（配置が無い・空なら全体を自動整列）**：崩すと、外部で書いた図を開くたびに位置が変わるか、欠けた表が原点に重なる。→ `src/QuickER.Gui/ViewModels/CLAUDE.documents.md`「文書と外部変更検知」

#### 外部変更の処理とドラッグの打ち切り
- **外部変更の処理は、クリーンとダーティに分かれる前に、進行中のドラッグを開始時点へ戻して打ち切る。反映済みの変更と処理中の再入は打ち切りより前に捨て、再入は処理の後に最新のディスクと 1 回だけ照らし合わせる**：動かした位置をコミットすると自動再読込が確認ダイアログへ化け、再入を畳まないと確認ダイアログが 2 枚重なる。→ `src/QuickER.Gui/ViewModels/CLAUDE.documents.md`「外部変更の処理とドラッグの打ち切り」

### 最終既知ハッシュ
- **保存・読込直後の最終既知ハッシュは書き出した／読み取った内容そのものから採る（ディスクを読み直さない）**：隙間に書いた外部内容を自分の内容と誤認し、次の Ctrl+S が照合を素通りする。→ `src/QuickER.Gui/ViewModels/CLAUDE.documents.md`「最終既知ハッシュ」

### 上書き保存の確認
- **上書き保存は書き込み前にディスクの現状を見て確認する**：外部の内容や将来版のデータを黙って消す。→ `src/QuickER.Gui/ViewModels/CLAUDE.documents.md`「上書き保存の確認」

### 自動保存の文書メタ
- **自動保存の文書メタは図の内容のハッシュを持ち、起動時に照合する**：落ちた後に別の図が前のファイルのパスつきで復元され、確認なしに上書きする。→ `src/QuickER.Gui/ViewModels/CLAUDE.documents.md`「自動保存の文書メタ」

### 表示の設定は変えた欄だけ書く
- **自動保存は、図の表示とパネルの設定を、画面へ当てた後の値から変わった欄だけ、読み直した設定ファイルへ書く。開いている文書の情報だけは毎回書く**：画面の値を全部書くと、読めなかったときの既定値や開いた時点の古い値で、触っていない欄を上書きする。→ `src/QuickER.Gui/ViewModels/CLAUDE.documents.md`「表示の設定は変えた欄だけ書く」

### 確認の間に変わった図
- **確認ダイアログの前に図から作った結果は、確認の後で `DiagramRevision` を比べ、変わっていれば当てずに取りやめる**：自動再読込やチャットの編集を古い結果で上書きして捨てる。→ `src/QuickER.Gui/ViewModels/CLAUDE.documents.md`「確認の間に変わった図」

### 図の一括置換
- **図の一括置換は `ClearDiagramCollections` を通して解除は Clear の後、`RunBulkDiagramUpdate` で再取得を最外側の終了時 1 回にする**：追跡が漏れて幽霊コマンドが積まれ、所要時間が要素数の積で伸びる。→ `src/QuickER.Gui/ViewModels/CLAUDE.editing.md`「図の一括置換」

#### Clear と購読解除の順序
- **購読の解除と追跡の終了は Clear の後に行い、解除の実体は `DetachEntityViewModel` と `DetachRelationshipViewModel` の 2 つだけにする**：Clear の通知は消えた要素を持たないので自動の解除が効かず、解除を先にすると、後始末のスナップショットの取り直しが旧要素を拾い直して追跡が復活する。→ `src/QuickER.Gui/ViewModels/CLAUDE.editing.md`「Clear と購読解除の順序」

#### RunBulkDiagramUpdate
- **スナップショットの取り直しは最外側の終わりに 1 回だけにし、Undo / Redo・整列・幅の自動調整・テーブルの削除も一括更新を通す。ドラッグの移動は軽い範囲 `RunDeferringLayoutRefresh` を使い、範囲は try / finally で必ず閉じる**：外すと時間がリレーション数×要素数で伸び、深さが残ると以後キャンバスとミニマップが更新されない。→ `src/QuickER.Gui/ViewModels/CLAUDE.editing.md`「RunBulkDiagramUpdate」

#### 選択・検索結果・作成中リレーションの解除
- **選択・検索結果・作成中リレーションの始点は図から外れた時点で解き、リレーションの作成モードは図を置き換えたら始点の有無に依らず解く**：追跡の外れた要素を編集して履歴に残らず、古い検索結果から削除すると同じ Id の別の表のクエリまで消え、残ったモードは新しい図のクリックでリレーションを作る。→ `src/QuickER.Gui/ViewModels/CLAUDE.editing.md`「選択・検索結果・作成中リレーションの解除」

### 名前の置換
- **検索からの名前の置換は、置けない名前を理由つきで断り、一括は履歴 1 件・改名の通知 1 回で当て、書き換えない制約名と生 SQL に残った古い名前と、条件に残っていたもう無い列の名前への改名を知らせる（断らない）。新しい名前の計算は `NameReplacement`、理由は `NameInputRules` だけが持つ**：1 件ずつ通知すると連鎖の改名（`a1 → a2`・`a2 → a3`）で名前付きクエリの条件が別の列を指し、計算を写すと 1 件ずつと一括で置ける名前が割れる。→ `src/QuickER.Gui/ViewModels/CLAUDE.editing.md`「名前の置換」

### Undo の追跡宣言
- **図の ViewModel の読み書きプロパティは「Undo で追跡する」か「履歴の外」のどちらかに宣言し、連動変更は 1 履歴に畳み、削除は `IndexedRemoval`**：表に無い新プロパティが履歴に残らず、連動変更が別履歴になる。→ `src/QuickER.Gui/ViewModels/CLAUDE.editing.md`「Undo の追跡宣言」

#### 全プロパティの宣言
- **図の ViewModel に読み書きプロパティ（setter が public か internal）を足したら、「Undo で追跡する」か「履歴の外（分類と理由つき）」に宣言し、追跡の宣言は `DiagramChangeTracker` の `Tracked*Properties` と一致させる**：反射で全数列挙して宣言と突き合わせるので、宣言を忘れるとその場で赤になる。→ `src/QuickER.Gui/ViewModels/CLAUDE.editing.md`「全プロパティの宣言」

#### 連動変更は 1 履歴に畳む
- **主キーの切り替えと種別の変更は、連動する NULL 許容・参照アクション・列ペアと合わせて 1 履歴にし、単発の記録を止めるのは Changing と Completed の間だけにする**：止めないと Undo 1 回で存在しなかった状態が残り、範囲を広げると切り替えの外の NULL 許容が履歴に残らない。→ `src/QuickER.Gui/ViewModels/CLAUDE.editing.md`「連動変更は 1 履歴に畳む」

#### 削除コマンドの位置の復元
- **削除コマンドは位置の記録と復元を `IndexedRemoval` に任せる**：リレーションが末尾へ戻ると、名前の無い外部キーの既定名が入れ替わる。→ `src/QuickER.Gui/ViewModels/CLAUDE.editing.md`「削除コマンドの位置の復元」

#### 子列の外部キーの印
- **列を子列にする操作（リレーションの追加・列ペアの変更）は、実行した時点の子列の外部キーの印を控えて Undo で戻す（`ForeignKeyMarkSnapshot`）**：戻さないと、手で付けた印が Undo で消え、保存する内容が元と一致しない。→ `src/QuickER.Gui/ViewModels/CLAUDE.editing.md`「子列の外部キーの印」

### 選択候補コレクションの同期
- **選択候補コレクションは `CandidateListSync.SyncTo`（Move）で同期し、選択中の項目を ItemsSource から外さない／当て直しは「候補へ足す → 選択 → 絞る」の順**：ComboBox が null を書き戻して正本を変え、Undo/Redo 中にアプリが落ちる。→ `src/QuickER.Gui/ViewModels/CLAUDE.editing.md`「選択候補コレクションの同期」

#### Move で並びを合わせる
- **コンボボックスの候補は Remove と Insert でなく Move で並びを合わせ、行が選んでいる親列は、候補キーでなくなってもその行の候補に残す**：削除と挿入で追うと同じ列が候補に増え、選択中の項目が一度でも消えると ComboBox が `null` を書き戻して正本を変える。→ `src/QuickER.Gui/ViewModels/CLAUDE.editing.md`「Move で並びを合わせる」

#### 選択を当て直す順
- **正本から行の選択を当て直すときは「当てる列を候補へ足す → 選択を当てる → 候補を絞る」の順にし、外す行は行リストから削除する前に切り離す。図から外れた要素の行の書き込みは正本を変えない**：切り離さないと削除の通知の最中の書き込みが正本を古い並びへ戻し、外れた要素に書くと Undo で戻る要素が欠ける。→ `src/QuickER.Gui/ViewModels/CLAUDE.editing.md`「選択を当て直す順」

### 列の削除とクエリの参照の通知
- **列や表が外れて切れた名前付きクエリの参照は、クエリを書き換えずにステータスバーで名指しし、列は Remove だけ、表は `EntityQueryRemoval.Remove` だけで拾い、1 回の操作の文は 1 つにする**：ステータスバーには最後の文だけが残り、一括更新の間に黙る形にすると列の追加の Undo を取りこぼす。→ `src/QuickER.Gui/ViewModels/CLAUDE.editing.md`「列の削除とクエリの参照の通知」

### 使えなくなった Include の通知
- **使えなくなった Include は、履歴の世代が進むたびに前回使えた集まりと比べて名指しし、図を丸ごと置き換える間は知らせず、終わりに（例外でも）集まりを取り直す**：取り直さないと置き換えた直後に前の図の Include を名指しし、例外の後に null のまま残すと、以後の編集で切れた Include を一度も知らせない。→ `src/QuickER.Gui/ViewModels/CLAUDE.editing.md`「使えなくなった Include の通知」

### 方言切替の確認
- **対象 DBMS の切替の確認は、切替先が受け付けない名前（取り込んだ名前）を DDL の入口と同じ判定で全件並べる**：黙って切り替えると、DDL を書き出すまで使えない名前に気づけない。→ `src/QuickER.Gui/ViewModels/CLAUDE.editing.md`「方言切替の確認」

### 一意制約の GUI
- **一意制約カード（行リストの構成列編集・UQ マーク・列削除でカスケード・名前の欄は図の制約名との重複を断る）**：重複選択や制約の変質、DDL の制約名の重複を防ぐ。→ `src/QuickER.Gui/ViewModels/CLAUDE.constraints.md`「一意制約の GUI」
- **カードのキー標識の論理の装い（破線の下線）は見えている標識の制約の状態だけで決め（`ColumnKeyMarkPalette.IsLogical`）、列の派生の状態 2 つは VM の論理の印の通知と列のルールの終わりで求め直す**：変更追跡で拾うとツール・Undo の書き込みを取りこぼし、下線が図の制約と食い違う。→ `src/QuickER.Gui/ViewModels/CLAUDE.constraints.md`「一意制約の GUI」

#### 制約名の重複
- **一意制約の名前の欄は、使えない名前と図の中のほかの制約名への書き換えを断り（判定はツールと同じ `NameInputRules`）、Undo / Redo の適用は検査を通さない。表の複製と貼り付けは、ぶつかるときだけ写した名前を外す**：検査を通すと履歴の往復が壊れ、写したまま残すと DDL に同じ制約名が 2 回出て SQL Server・PostgreSQL・Oracle で断られる。→ `src/QuickER.Gui/ViewModels/CLAUDE.constraints.md`「制約名の重複」

### 主キーの順序の GUI
- **主キーの順序の GUI（`EntityViewModel` の保持とミラー、`SetPrimaryKeyCommand` で 1 履歴）**：取込→保存で順序が消え、ロックを迂回する。→ `src/QuickER.Gui/ViewModels/CLAUDE.constraints.md`「主キーの順序の GUI」

#### EntityViewModel の保持
- **`EntityViewModel` は主キーの順序を防御コピーで持って `ToModel()` で書き戻し、VM の merge の規則は Model と同じにして片方だけ変えない**：書き戻しを外すと「取込→保存」で順序が静かに消える。→ `src/QuickER.Gui/ViewModels/CLAUDE.constraints.md`「EntityViewModel の保持」

#### 主キーの順序カード
- **主キーの順序カードに列の選択を置かず、行は作り直さずに使い回す**：列の選択を置くと、リレーションに参加する列のロックをパネルから迂回でき、行を毎回作り直すとキーボードフォーカスがカードの外へ失われる。→ `src/QuickER.Gui/ViewModels/CLAUDE.constraints.md`「主キーの順序カード」

#### SetPrimaryKeyCommand
- **`SetPrimaryKeyCommand` は (IsPrimaryKey, IsNullable) と順序リストを 1 履歴で往復し、IsPrimaryKey → IsNullable の順に当て、「変化なし」は実効順でなく保存リストと膜で判定する**：主キーの間は NULL 許容の書き込みが握り潰され、実効順で比べると同じ並びを明示する変更（ピン留め）を取りこぼす。→ `src/QuickER.Gui/ViewModels/CLAUDE.constraints.md`「SetPrimaryKeyCommand」

### リレーションの GUI
- **リレーションの GUI（ペア行エディタ・親 PK 全列の自動ペア化・列削除で全ペアクリア・追加中の行の消えた列の選択を外す）**：自動ペア化が単独の `id` を誤爆する。消えた列を選んだままの行から組むと、保存した図を開けなくなる。→ `src/QuickER.Gui/ViewModels/CLAUDE.constraints.md`「リレーションの GUI」
- **同じ親子の 2 本目のリレーションは作れ、列ペアの編集は同じ親子のほかのリレーションと同じ列ペアの集合になるときだけ断る（判定はツールと同じ `Relationship.FindSameForeignKey` の 1 か所・断ったら行の選択を正本へ戻す）**：判定を写すとツールと GUI で通る形が割れ、当てると DDL に同じ外部キーが 2 本出て DB に断られ、選択を戻さないと行の通知の後段が重複を正本へ書く。→ `src/QuickER.Gui/ViewModels/CLAUDE.constraints.md`「リレーションの GUI」

#### 同じ 2 表の間の線
- **同じ 2 表の間の線は番号ごとに平行にずらし（自己参照は同心のループ・本数 1 の座標は変えない）、番号は図の並びから、リレーションの増減の後と一括更新の終わりの 2 か所だけで振り直す**：振り直しを外すと作成・削除・Undo の後に線が重なったまま残り、後ろの線を画面で選べない。→ `src/QuickER.Gui/ViewModels/CLAUDE.constraints.md`「同じ 2 表の間の線」
