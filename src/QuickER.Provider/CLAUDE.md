# QuickER.Provider

このファイルの範囲は、DB 取込・型表記・差分と同期のうち、方言をまたいで守る規則。
方言ごとの事実（カタログの読み方・同期スクリプトの書き方・型カタログと型マッパーの値）は各方言の CLAUDE.md（`src/QuickER.Provider.SqlServer/CLAUDE.md` など 5 つ）に書く。

目次（大見出しは 3 つ）：

- 取込：DB のカタログから図を作るときの規則（取込警告・名前の衝突・取込の範囲の外の物・接続とコマンド）
- 型表記：型の綴りの正規化と比較、`SqlTypeText` の安全パターン、`TryFormat` が書き出さない型、方言切替の読み替え
- 差分と同期：`SchemaDiffService` → `SyncPlanner` → 方言の `ISyncScriptBuilder` の 2 段構造と、計画が守る順序・依存・警告、SQL の信頼境界

このファイルは索引で、フォルダのファイルを読むと自動で読まれる。詳細のファイル（`CLAUDE.話題.md`）は自動では読まれないので、触る前に下の表の先を読む。

## 読む順（作業 → 読むファイル）

- 方言の取込（インポータ）・取込警告・接続とコマンドを直す：`src/QuickER.Provider/CLAUDE.import.md`
- 型の表記の正規化・型カタログ・型マッパー・方言切替の型の変換を足す・直す：`src/QuickER.Provider/CLAUDE.type-notation.md` と、その方言の `CLAUDE.md` の「型表記」 → 解析できない型・出せない型表記の告知・取り込んだ表記の再適用は `src/QuickER.Provider/CLAUDE.import.md`、図と違う方言の DDL（`DiagramDialectSwitch`）は `src/QuickER.Provider/CLAUDE.ddl-names.md`
- DDL の生成・DDL のファイルの書き出し・名前の検証・識別子のクォートを直す：`src/QuickER.Provider/CLAUDE.ddl-names.md` → DDL の制約の行と列ペアの並びは `src/QuickER.Provider/CLAUDE.sync-keys.md`、NULL 許容・説明・参照アクション・論理の制約・主キーと同じ列集合の一意制約の出し方は `src/QuickER.Provider/CLAUDE.sync-diff.md`
- 差分の比べ方（`SchemaDiffService`）・列の属性・論理の制約を直す：`src/QuickER.Provider/CLAUDE.sync-diff.md` → 外部キー・一意制約・主キーの差分は `src/QuickER.Provider/CLAUDE.sync-keys.md`、列の型の比べ方は `src/QuickER.Provider/CLAUDE.type-notation.md`
- 同期の計画に、項目を外す規則を足す・直す：`src/QuickER.Provider/CLAUDE.sync-selection.md` → 規則が読む同期後の状態は `src/QuickER.Provider/CLAUDE.sync-plan.md`
- DB が断る変更の初めの選択・「止まります」の知らせ・必ず断られる文の並べ替え・一緒に選べば通る変更を直す：`src/QuickER.Provider/CLAUDE.sync-refused.md` → 名前の相手の求め方は `src/QuickER.Provider/CLAUDE.sync-selection.md`、画面の側は `src/QuickER.Db.UI/CLAUDE.md`
- 文の型を足す・方言ビルダーを直す：`src/QuickER.Provider/CLAUDE.sync-plan.md` → 文を組む側は `src/QuickER.Provider/CLAUDE.sync-scheduling.md`、SQL に書く名前・コメント・固定文は `src/QuickER.Provider/CLAUDE.ddl-names.md`、列の変更の文が保つ属性は `src/QuickER.Provider/CLAUDE.sync-diff.md`
- 計画の警告を足す・直す：`src/QuickER.Provider/CLAUDE.sync-scheduling.md`（計画の評価の規則）→ 既存の行で断られうる文の名指しは `src/QuickER.Provider/CLAUDE.sync-keys.md`
- 主キー・一意制約・候補キーの同期を直す：`src/QuickER.Provider/CLAUDE.sync-keys.md` → `src/QuickER.Provider/CLAUDE.sync-foreign-keys.md`、主キーと同じ列集合の一意制約は `src/QuickER.Provider/CLAUDE.sync-diff.md`
- 外部キーの外し直し・前寄せ・追加の並びを直す：`src/QuickER.Provider/CLAUDE.sync-foreign-keys.md` → `src/QuickER.Provider/CLAUDE.sync-keys.md` と、位置の状態の `src/QuickER.Provider/CLAUDE.sync-scheduling.md`
- テーブルの再構築（SQLite）を直す：`src/QuickER.Provider/CLAUDE.table-rebuild.md` → `src/QuickER.Provider.Sqlite/CLAUDE.md`
- 止まった同期の後の、外れたままの制約の一覧と戻す文を直す：`src/QuickER.Provider/CLAUDE.sync-restore.md` → 確かめる網は `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.loss.md`「途中で止まった同期の一覧（関係 N5）」
- 上のどの同期の変更でも、確かめる総当たりと期待の行：`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`

## 設計判断と不変条件の索引

各行は「何を守るか：壊すと何が起きるか。→ 詳細の場所」。ガードは詳細の側に書く。

### 取込

#### プロバイダの対称性
- **プロバイダの対称性**：5 方言は SchemaImporter／`DdlGeneratorBase` 派生／型マップ／実 DB 統合テストの同じ構造を持ち、インポータの基底クラス化は意図的に見送る。共有部品は `ForeignKeyRelationshipBuilder`・`UniqueConstraintImportBuilder`・`SchemaTableEntry`。→ `src/QuickER.Provider/CLAUDE.import.md`「プロバイダの対称性」

#### 取込の原則と取込の範囲
- **取込は DB が宣言したとおりの型・制約だけを持ち帰り、持ち帰れなかったものは黙らせない（無効化された制約は取り込まず告げ、意味モデルが持たない物は基底の形へ落として取込警告で告げる。型カタログが解析できない DB 型は 5 方言とも string へ落とし、取込警告でなく生成時 Info で名指しする）**：型カタログの分まで取込警告にすると、承知で使う型が取り込むたびに鳴って形骸化する。→ `src/QuickER.Provider/CLAUDE.import.md`「取込の原則と取込の範囲」

#### 計算列と生成列
- **計算列・生成列は `Column.IsComputed` を立てて取り込み、判定はカタログの事実で行って語彙の部分一致にしない。意味モデルは式を持たないので、式の喪失を `ComputedColumnExpressionLost` で告げる**：方言ごとの判定は各方言の CLAUDE.md「取込」にある。→ `src/QuickER.Provider/CLAUDE.import.md`「計算列と生成列」

#### 取込警告
- **取込は宣言どおりだけを持ち帰り、持ち帰れなかったものは取込警告で告げる**：文言は `SchemaImportWarningText` だけが持ち、表示側は飾りだけ。黙ると後で DDL・同期が図全体ごと止まる。取込の範囲の正本は `docs/database.md`（.ja）。→ `src/QuickER.Provider/CLAUDE.import.md`「取込警告」

#### データベースにだけある物の一覧
- **図に入らない物（インデックス・トリガー・CHECK・既定値など）の一覧は画面に出すためだけの情報で、差分・計画・DDL・生成は読まない。計画に要る事実は `SyncPlanContext` の項目に、読む規則の宣言つきで足す。一覧を読めないときは一部も出さず `null` と警告にして、図の取込は続ける。式と本文は `SELECT` しない**：計画が読むと、カタログを読めなかった取込と物の無い DB で結果が割れ、一部だけを出すと読めなかった物が DB に無いように見える。→ `src/QuickER.Provider/CLAUDE.import.md`「データベースにだけある物の一覧」

#### 範囲外を参照する外部キー
- **範囲外を参照する外部キーは除外して `ForeignKeyOutsideScope` で告げ、告知は取り込んだ子表の分だけにする（捨てた表の外部キーは名指ししない＝`TryGetExact` で引く）**：親が図に無いのでリレーションにできない。→ `src/QuickER.Provider/CLAUDE.import.md`「範囲外を参照する外部キー」

#### 大文字小文字だけ違うテーブル名
- **大文字小文字だけ違う表名・列名は後着を捨て、全解決点を序数一致で引く**：捨てるだけでは採用した表へ列・制約が混ざる。→ `src/QuickER.Provider/CLAUDE.import.md`「大文字小文字だけ違うテーブル名」

#### 大文字小文字だけ違う列名
- **同じ表で大文字小文字か前後の空白だけ違う列名は後着を捨てて `ColumnNameCollision` で告げ、カタログの行から列を引く箇所はすべて綴りまで一致の `TryGetColumnExact` を使う（SQLite の外部キーの親の列は `REFERENCES` の綴りで返るので、採用した列のカタログ上の名前へ直してから渡す）。捨てた列を含む一意制約・外部キーは作らずに黙る**：捨てた列の印・説明・制約は、採った列へ混ぜない。→ `src/QuickER.Provider/CLAUDE.import.md`「大文字小文字だけ違う列名」

#### ドットを含むテーブル名
- **最初の `.` で分けて元へ戻らない表名は取り込まない**：別の表として読まれる。判定は `SchemaImportTableNames` の 1 つだけ。→ `src/QuickER.Provider/CLAUDE.import.md`「ドットを含むテーブル名」

#### 出せない型表記の告知
- **出せない型表記は取込完了時に 5 方言すべてで告げる**：黙って入れると後の DDL・同期が全テーブルごと止まる。→ `src/QuickER.Provider/CLAUDE.import.md`「出せない型表記の告知」

#### 取り込んだ表記の再適用
- **取り込んだ型表記はその方言の DDL として再適用できる（不動点）**：再適用できない表記はその図を DDL にも同期にも使えなくする。→ `src/QuickER.Provider/CLAUDE.import.md`「取り込んだ表記の再適用」

#### コマンドのタイムアウト
- **取込・同期のコマンドは `DbCommands.Create` で作る**：生成箇所ごとに書くとタイムアウトが静かに漏れる。→ `src/QuickER.Provider/CLAUDE.import.md`「コマンドのタイムアウト」

#### 接続文字列の TLS 要求水準
- **`DbSslMode` の未指定はビルダーへ代入しないことで表し、保存は名前で行う**：既定値の代入で既存の接続文字列が変わり、整数保存では列挙の追加で無言の降格になる。→ `src/QuickER.Provider/CLAUDE.import.md`「接続文字列の TLS 要求水準」

### 型表記

#### 型表記の比較は取込の表記へ寄せる
- **型表記の比較は方言の `*TypeNotation.Normalize`（取込の表記）へ寄せ、差分・同期は `SyncDialectCapabilities.AreSameType` を通す**：素の比較だと同期しても消えない ALTER COLUMN が出る。→ `src/QuickER.Provider/CLAUDE.type-notation.md`「型表記の比較は取込の表記へ寄せる」

#### SqlTypeText の安全パターン
- **型の書き方は `SqlTypeText` が「任意の 1 語か決まった名前＋引数＋決まった後ろの語の並び」に限り、書き出す先の方言を省略できない引数で受ける（方言の違いは Dialects の `TypeNameWords`）。列定義の句の語を断り、値リスト型に長さの上限を掛けない**：1 語の名前や引数の形まで限ると、実在の型の 1 列で図全体が止まる。→ `src/QuickER.Provider/CLAUDE.type-notation.md`「SqlTypeText の安全パターン」

#### TryFormat が書き出さない型
- **`TryFormat` は書き出せない型（負のスケール・長さ無し・精度なし・方言の上限超え）を false で返す**：true だと方言切替が適用で失敗するか意味の違う型を黙って作る。→ `src/QuickER.Provider/CLAUDE.type-notation.md`「TryFormat が書き出さない型」

#### クエリのパラメータの型解決
- **クエリのパラメータには列の制約を当てない（可変長の長さ無しは無制限・固定長は入れない）**：巻き込むと動いているクエリが生成時エラーへ落ちる。→ `src/QuickER.Provider/CLAUDE.type-notation.md`「クエリのパラメータの型解決」
- **名前付きクエリの型トークンが図の方言で使えるか・C# の型・使えない理由・代わりのトークン・候補は `QueryTypeTokenResolver` だけが答え、生成の型解決と同じ本体を通す。綴りの意味が割れるときは代わりを勧めない**：入口ごとに一覧を持つと、画面が使えると答えた型で生成が止まる。確かでない代わりを勧めると、利用者のつもりと違う型のクエリができる。→ `src/QuickER.Provider/CLAUDE.type-notation.md`「型トークン 1 つの判定（QueryTypeTokenResolver）」

#### スケールの符号
- **スケールの符号は 3 箇所同時に許し、型マッパーは負のスケールを読まない**：片肺だと取り込んだ列のトークンが読み戻せない。→ `src/QuickER.Provider/CLAUDE.type-notation.md`「スケールの符号」

#### 方言切替の精度の読み替え
- **精度なしの Decimal を 38 桁へ読み替えるのは方言切替（`DiagramTypeConverter`）だけ**：`TryFormat` へ移すとトークン・リバース・パラメータまで黙って 38 桁へ化ける。→ `src/QuickER.Provider/CLAUDE.type-notation.md`「方言切替の精度の読み替え」

#### 型マッパーは読み取る経路が読み書きできる型へ写す
- **型マッパーは読み取る経路が読み書きできる型へ写す（ADO の SQL Server・SQLite はドライバが返す CLR 型、ほかの 3 方言は生成 EF Core のコードとそのプロバイダが読み書きできる型。PG の時間帯の語・timetz・inet、Oracle の LOCAL TIME ZONE と単位語、MySQL の tinytext、SQL Server の float(n)）。正規型の C# 型と違う写し方は型の表の宣言のセルの例外と docs の csharp-types の表の両方に書く**：違う型だと読み取りが `InvalidCastException` で表ごと使えないか、小数秒が落ちる。→ `src/QuickER.Provider/CLAUDE.type-notation.md`「型マッパーは読み取る経路が読み書きできる型へ写す」

### 差分と同期

#### 2 段構造と方言の宣言
- **同期は差分 → 方言中立の計画 → 方言の SQL の 2 段で、方言差は既定値の無い `SyncDialectCapabilities` で宣言する**：既定値があると足した能力を書き忘れた方言が黙って旧来の値で動く。→ `src/QuickER.Provider/CLAUDE.sync-plan.md`「2 段構造と方言の宣言」
- **`SyncPlanner.BuildPlan` は計画器（`StepPlanner.Plan`）が作った文の並びの計画をそのまま返し、文で表せない項目は名指しした `InvalidOperationException` で断る**：黙って項目を計画から落とすか、方言ビルダーの奥で別の例外になる。→ `src/QuickER.Provider/CLAUDE.sync-plan.md`「2 段構造と方言の宣言」

#### live の状態と識別の型
- **同期の計画は DB の今の図を `LiveSchema` からだけ読み、表・列・制約の照合は識別の型の `Of` で作ったもので行う**：段ごとに文脈の live の図から索引・一覧を作り直すと、表の引き方・外部キーの解き方・実効名が段ごとに割れる。→ `src/QuickER.Provider/CLAUDE.sync-plan.md`「live の状態と識別の型」

#### 同期後の状態と時点
- **同期の計画は同期後の事実を `PostSyncSchema` からだけ求め、どの時点の並びから求めるか（`PlanStage`）を呼び出しに書き、時点は 1 つへそろえない**：段ごとに求め直すと同じ材料の求め方が割れ、時点で答えの変わる材料（外す一意制約・同期後の一意制約・項目が外す外部キー）を違う時点の並びから読むと計画が変わる。→ `src/QuickER.Provider/CLAUDE.sync-plan.md`「同期後の状態と時点」

#### 生成 SQL の固定文
- **生成 SQL の固定文は英語が正本**：→ `src/QuickER.Provider/CLAUDE.ddl-names.md`「生成 SQL の固定文」

#### DDL のスクリプトファイルの書き出し（DdlScriptFile）
- **DDL をファイルへ書く入口（GUI の書き出し・CLI の `quicker ddl`・MCP の `generate_ddl`）は `DdlScriptFile.Write` を通し、MySQL の接続を整える文（`SET NAMES`）は目印の後に書き、CLI は 1 行目が目印のファイルだけを上書きする**：写すと入口ごとに文字コード・BOM が割れて同じ図の DDL のバイトが変わり、文が抜けると UTF-8 でない接続で説明や名前が別の文字になり、目印の比べ方を緩めると手で書いた SQL を黙って上書きする。→ `src/QuickER.Provider/CLAUDE.ddl-names.md`「DDL のスクリプトファイルの書き出し（DdlScriptFile）」
- **同期スクリプトのファイルは `SyncScriptFile.Write` だけが書き、画面のスクリプトを変えずに先頭のコメントと接続を整える文（MySQL の `SET NAMES`）だけを足し、1 行目を DDL の目印と違う文にし、方言ごとの手で流すときの注意（`ISyncScriptBuilder.ManualRunNotes`・既定なし）を書く**：本文を変えると確かめた SQL と流す SQL が違い、目印が同じだと CLI の `quicker ddl` が黙って上書きし、SQLite の注意が抜けると BEGIN で包んで流した利用者の参照元の行がエラーなしで消え、`SET NAMES` が抜けると UTF-8 でない接続で既定値の文字が `?` に変わる。→ `src/QuickER.Provider/CLAUDE.ddl-names.md`「同期スクリプトのファイルの書き出し（SyncScriptFile）」

#### 図と違う方言の DDL（DiagramDialectSwitch）
- **CLI の `quicker ddl` と MCP の `generate_ddl` は、図と違う方言を明示されると `DiagramDialectSwitch.Switch` の 1 か所で GUI の対象 DBMS の切替と同じ型の変換を図の写しに掛けて書き、同じ方言では図をそのまま書く（図のファイルは変えない）**：変換しないと書かれたままの型を別の方言の DDL にして DB に断られ、同じ図・方言の DDL が GUI と CLI・MCP で割れる。入口ごとに写すと変換の結果と名指す列が CLI と MCP で割れる。→ `src/QuickER.Provider/CLAUDE.ddl-names.md`「図と違う方言の DDL（DiagramDialectSwitch）」

#### 制約名の正本と識別子の分割クォート
- **制約名の安全化と既定名の正本は Model の `ConstraintNames`、識別子は 5 方言対称に分割クォートする**：方言側に写しを置くと DDL と同期の名前が割れる。→ `src/QuickER.Provider/CLAUDE.ddl-names.md`「制約名の正本と識別子の分割クォート」

#### SQL の信頼境界
- **SQL の信頼境界（動的 SQL の二段エスケープ・`--` コメントは `SqlComment.Sanitize`・型は `SqlTypeText`・名前の入口検証）**：外すと名前 1 つで同期が壊れるか別の表の制約を外す。→ `src/QuickER.Provider/CLAUDE.ddl-names.md`「SQL の信頼境界」「利用者が付けた名前の上限」（C# 側は `src/QuickER.CodeGen.CSharp/CLAUDE.md`「名前・型文字列の信頼境界（C# 生成側）」）

#### 利用者が付けた名前の上限
- **利用者が付けた名前は縮めずに DDL・同期の入口で上限と表せない文字を断る**：名前を拾い忘れた種類だけが黙って DB に届く。→ `src/QuickER.Provider/CLAUDE.ddl-names.md`「利用者が付けた名前の上限」
- **空（空白だけも同じ）の表・修飾の左右・列の名前は DDL・同期の入口が場所を名指しして断り、SQLite は修飾の無い空の名前だけを通す（既定値なしの宣言 `AcceptsBlankNames`）。制約を外す文の列と参照先は断らず、名前の無い制約は既定の名前で作る**：通すと空の識別子を DB が断り、暗黙コミットの方言では先に外した外部キー・一意制約が消えたまま残る。外す文まで断ると、DB にある空白だけの名前の列の制約を外せない。→ `src/QuickER.Provider/CLAUDE.ddl-names.md`「利用者が付けた名前の上限」
- **同期スクリプトの入口の名前の検証は、スクリプトに書く名前だけを見て、文の型の名前を運ぶメンバーは、名前の出どころの宣言か理由つきの「名前でない」の一覧のちょうど一方にある（DDL 生成の入口は図の全部の名前を見る）**：書かない名前で断ると、選択から外した列や取り込んだ表のほかの名前のせいで、その表を同期で変えられない。メンバーを足して宣言を忘れると、その名前だけが検証されずに SQL へ届く。→ `src/QuickER.Provider/CLAUDE.ddl-names.md`「利用者が付けた名前の上限」

#### 差分の名前の綴り
- **差分は大文字小文字だけ違う表・列を live の綴りへ揃えた複製で組み、外部キーの既定名と一意制約の合成名は揃える前の図から求める**：揃えないと引用識別子の方言でスクリプトが相手を指せず、揃えた綴りから名前を求めると、上限で縮めた既定名のハッシュが DDL と食い違って偽の作り直しが出る。→ `src/QuickER.Provider/CLAUDE.sync-diff.md`「差分の名前の綴り」

#### 既定のスキーマの表
- **図に既定のスキーマを付けて書いた表（SQL Server の `dbo.Orders`・PostgreSQL の `public.orders`）は、差分と DB の取り直しのマージが `DefaultSchemaTables` の 1 つの規則で DB の表と組み、付けた名前と付けない名前の両方がある図は差分が名指しして断る（DDL の生成は断らない）**：写すと同期では同じ表・取り直しでは別の表になり、DB にある表の追加と削除が出るか、取り直しで配置とメモを失う。→ `src/QuickER.Provider/CLAUDE.sync-diff.md`「既定のスキーマの表」
- **SQL Server・PostgreSQL の同期の SQL は、修飾の無い表を、DB にある表も作る表も既定のスキーマ付きで書く（付けるのは計画を返す直前の 1 か所）。DDL の生成は、図がスキーマの名前を持たなければ図の名前のまま書く**：付けないと、既定のスキーマがほかにある利用者の同期が、比べた表でなく別のスキーマの同じ名前の表を変え、作った表も次の差分で図と合わない（SQL Server はその表の削除、PostgreSQL は同じ追加がまた出る）。→ `src/QuickER.Provider/CLAUDE.sync-plan.md`「SQL に書く表のスキーマ」

#### 図のスキーマの名前
- **図が修飾の無い表のスキーマの名前を持てば、取込・差分・計画・DDL の全部へ同じ値を省略できない引数で渡し、DB に無いスキーマは比べる前に止め、図に無いほかのスキーマの表は削除の候補に出さない**：片方だけに渡すと、読んだスキーマと違うスキーマの同じ名前の表を変える。止めないと差分が全部の表の追加になり、候補に出すと、図の値を変えただけで前のスキーマの表が全部消す候補になる。→ `src/QuickER.Provider/CLAUDE.sync-diff.md`「図のスキーマの名前」

#### DB の取り直しのマージ
- **DB の取り直しのマージは、DB が持てないもの（多対多・列ペアの無い線・論理の制約・図だけの印。SQLite では説明と制約の名前も）を現在の図から保ち、落ちる線・重なって落ちる表・種類の変わる線を確認で名指しする**：保たないと、DB が何も変わっていない取り直しで、利用者が図に書いた線・説明・名前が黙って消える。→ `src/QuickER.Provider/CLAUDE.sync-diff.md`「DB の取り直しのマージ」

#### 複合外部キーの列ペアの並び
- **複合外部キーの列ペアは差分で並びを比べず、DDL・同期は参照先の（同期後の）キーの並びで出す**：並びのまま付け直すと失敗し、差分が並びを比べると永久に食い違う。→ `src/QuickER.Provider/CLAUDE.sync-keys.md`「複合外部キーの列ペアの並び」

#### 外部キーの作り直しの畳み込み
- **外部キーの作り直しは `AlterForeignKey` 1 項目へ畳み、計画の入口で展開する。差分は外部キーを本数で比べる**：2 項目のままだと既定の追加だけが名前の重複で失敗する。→ `src/QuickER.Provider/CLAUDE.sync-keys.md`「外部キーの作り直しの畳み込み」

#### 一意制約の差分
- **一意制約の差分は名前の段 → 列の並びの段で組み（DB の同じ制約かは列の並びで、一意性と外部キーの支えは列集合で比べる）、同じ実効名・並びだけ違う追加と削除は `AlterUniqueConstraint` へ畳んで展開する。追加・作り直しの列の並びが、同期後も残る live の一意制約と同じなら、その一意制約の変更を前提にする項目として外す**：列集合だけで組むと名前を保った制約の追加が同じ名前で失敗し、展開を外すと作り直しが黙って消え、残る一意制約を見ないと既定の選択で同じ列に一意制約が重なる（Oracle は ORA-02261）。→ `src/QuickER.Provider/CLAUDE.sync-keys.md`「一意制約の差分」
- **自動採番の列が図に残る間、その列を支える最後の索引になる一意制約の削除は差分に出さない（全部が無くなるなら DB の並びで最初の 1 つを残す。支えの事実は取込の `AutoIncrementColumns`）**：出すと、MySQL で採番のための一意制約の削除が比較のたびに出て、選ぶと 1075 で必ず断られる。→ `src/QuickER.Provider/CLAUDE.sync-keys.md`「一意制約の差分」

#### 一意制約の照合キーと付け直し
- **CREATE TABLE の制約行は `TableConstraintLineBuilder` が単一正本（表を作る文が黙って捨てる同じ列の並びの一意制約は、宣言 `CreateTableUniqueConstraints` の方言＝PostgreSQL で表の後ろの ALTER TABLE へ分ける）、DB の一意制約の照合キーは `UniqueConstraintKey`（表＋名前＋列集合）**：再インライン化すると同期で作った表だけ UNIQUE が無くなり、分けないと PostgreSQL で作った表の一意制約が図より少なく次の比較で追加が出て、キーから名前を外すと双子の一意制約の片方が残って列の変更が止まり、名前の無いものを列集合で組むと SQLite の並び違いの双子の片方の削除で両方が消える。→ `src/QuickER.Provider/CLAUDE.sync-keys.md`「一意制約の照合キーと付け直し」

#### 主キーの同期
- **主キーの同期は 3 フェーズで、旧主キーに支えられた FK を外して付け直し、新しい主キー列は NOT NULL にする**：→ `src/QuickER.Provider/CLAUDE.sync-keys.md`「主キーの同期」
- **DB が主キーへ入れられない計算列（既定値なしの宣言 `ComputedColumnInPrimaryKey`＝SQL Server は NULL 許容の計算列・MySQL は仮想の生成列）を新しい主キーへ入れる主キーの変更は、必ず断られる変更として知らせ、主キーに入る計算列には NOT NULL 化の列の変更を足さない。生成列が仮想かは取込が計画の文脈へだけ持ち帰る**：知らせずに流すと、MySQL では主キーが消えたまま残る。永続の生成列まで数えると、通る変更を偽って知らせる。計算列へ NOT NULL 化を足すと SQL Server が 4928 で断る。→ `src/QuickER.Provider/CLAUDE.sync-refused.md`「計算列を主キーへ入れる変更」

#### 候補キーの証明
- **候補キーは列の集合の完全一致で、暗黙に付け直すすべての外部キーについて証明し、証明できない付け直しは警告して暗黙コミットの方言では最後へ回す**：並べないと警告していない外部キーまで巻き添えで消え、主キーの変更の付け直しにだけ掛けると、参照先の一意制約を外しながら列の変更で付け直す外部キーが名指しされずに消えたまま残る。→ `src/QuickER.Provider/CLAUDE.sync-keys.md`「候補キーの証明」

#### 外部キーの追加の並び
- **暗黙コミットの方言の外部キーの追加は、そのまま付け直す → 参照アクションだけを変える作り直し → 親か列の組を変える作り直し → 新しい外部キー → 候補キーを証明できないの順に並べる（組み立ての `ForeignKeyAddOrder` の 1 か所）**：新しい外部キーか親を移す作り直しを既存の行（親の無い値）が断ると、後ろの付け直しが走らず外した外部キーが消えたまま残る。参照アクションだけの作り直しを順位 0 に混ぜると、定義で断られる形（SQL Server の NOT NULL の子の列への SET NULL）がそのままの付け直しの前に残る。→ `src/QuickER.Provider/CLAUDE.sync-foreign-keys.md`「外部キーの追加の並び」

#### 外部キーを支えうるキー
- **親のキーが外部キーを支えうるか（MySQL は参照する列を先頭に並べるキーも）は `CanSupportForeignKey` の 1 か所で決め、前寄せ・一意制約の削除の警告・主キーの変更の外し直しが通す**：写しが割れると、MySQL で前寄せした一意制約の削除を警告が名指しせずに 1553 で断られ、警告を飛ばした外部キーを外し直しも付け直さない。→ `src/QuickER.Provider/CLAUDE.sync-foreign-keys.md`「外部キーを支えうるキー」
- **前寄せのキーの削除で、ほかのキーが残れば外部キーが残るかは既定値なしの宣言 `ForeignKeySupportAfterKeyDrop` で決め（Oracle は外部キーが結んだキー 1 つ＝取込の事実 `ForeignKeyBindings`・事実が無ければ結んでいるとみなす、MySQL は参照する列と列も並びも同じキー）、列集合の `CanSupportForeignKey` で数えない**：数えると、Oracle で結んだ主キーの解除・MySQL で並びの違うキーか長いキーしか残らない削除を前寄せせず、断られる前に外した兄弟の外部キーが消えたまま残る。→ `src/QuickER.Provider/CLAUDE.sync-foreign-keys.md`「外部キーを支えうるキー」

#### 外部キーの暗黙の外し直し
- **前寄せ（判定は `Refusals.FindCertain`・移すのは `MoveFirst.Apply`）は先頭の位置で断られる文を選ぶ。キーの削除の組は後ろで付け直す削除を最後へ回し、付け直すキーが 2 つ以上なら一意制約の作り直し 1 つを取り下げて名指しし、取り下げた項目を除いて選択からやり直す（`UniqueRebuildWithdrawal`）**：同期後の両端で判定すると通る文を先頭へ移し、断られる文が元の位置に残って、その間に外した制約が消えたまま残る。付け直す削除を組の前に置くと、それが通った後に組の最後が断られ、作り直す一意制約が消えたまま残る。→ `src/QuickER.Provider/CLAUDE.sync-foreign-keys.md`「外部キーの暗黙の外し直し」
- **断られるとみなす文（前寄せの等級 Presumed）は、同じキー・同じ列に触る制約を外す文を追い越して前寄せしない。前提が付け直しの無い利用者の選んだ削除だけなら連れて移し、付け直す前提か計画が足した削除があれば移さずに名指しする（`MoveFirstPrerequisites`）**：追い越すと、MySQL・Oracle で通るはずの同期が 1 文目で必ず断られる。付け直す前提を連れて移すと、断られたときに外部キーが消えたまま残る。→ `src/QuickER.Provider/CLAUDE.sync-foreign-keys.md`「外部キーの暗黙の外し直し」
- **外部キーを張ったまま列を伸ばす変更を DB が受けるかは、既定値なしの宣言 `ForeignKeyColumnWidening` と取込の列の最大バイト数（MySQL だけが埋める・図に保存しない）で `WidensForeignKeyColumnInPlace` の 1 か所が決め、前寄せは受ける変更を断られる文に数えない。事実の無い列・割り切れない事実・文字集合を変える変更は断られる文に数える（保守側）**：数えると、MySQL が受ける子の端の長さだけの変更を前寄せし、断られる親の変更が後ろに残って、その間に外した外部キーが名指しされずに消えたまま残る。→ `src/QuickER.Provider/CLAUDE.sync-foreign-keys.md`「外部キーの暗黙の外し直し」
- **外部キーの暗黙の外し直しは付け直せない外部キーを外したまま残さない。「この同期で型が決まる列」は `PostSyncSchema.TypeDecidingColumns`、付け直せるかは組単位で `PlanFacts.CannotReaddWithPostSyncTypes` の 1 か所が決める。列が空でないと通らない列の変更を挟んで外して付け直す制約は、`RefusableChangeNaming.Constraints` が全部名指しする。外し直さない方言の前寄せの型の判定は、既定値なしの 3 値の宣言 `IncompatibleForeignKeyTypeVerdict`（断る・受ける・分からない）で読み、断ると測った組を先に、分からない組は必ず断られる文が無いときだけ前寄せする**：暗黙コミットの方言で外部キーが消えたまま残る。DB が受け入れている型の違う外部キーを偽の型の食い違いで残し、主キーの解除が必ず失敗する。Oracle で行のある列の精度を下げると、名指しされずに外した制約が消えたまま残る。DB が受ける列の変更を前寄せすると、その変更が先頭で通り、断られる文が後ろに残る。→ `src/QuickER.Provider/CLAUDE.sync-foreign-keys.md`「外部キーの暗黙の外し直し」
- **暗黙コミットの方言で、断られるとみなす文（前寄せの等級 Presumed）を前寄せした計画は、後ろに残った断られるとみなす文の前で外して後ろで付け直す制約を `ConstraintRebuildAroundPresumedRefusal` で名指しする（必ず断られる文を前寄せした計画では名指ししない）**：名指ししないと、Oracle の測っていない型の組の列の変更・MySQL の子の端のキーの削除が 2 つある同期で、前寄せした文が通って後ろの文が断られ、外した外部キーが知らされずに消えたまま残る。→ `src/QuickER.Provider/CLAUDE.sync-foreign-keys.md`「外部キーの暗黙の外し直し」
- **選んだ外部キーの追加・作り直しを警告で名指しする名前は、スクリプトが付ける名前（`SelectedForeignKeyName`）の 1 か所で作る**：名前の無い同じ組の 2 本目の警告が、DB にある無関係な外部キーを名指しする。→ `src/QuickER.Provider/CLAUDE.sync-foreign-keys.md`「外部キーの暗黙の外し直し」

#### 既存の行で断られうる文の名指し
- **暗黙コミットの方言では、既存の行で断られうる文の前で外して後ろで付け直す制約と後の変更のために外す制約を、`RefusableChangeNaming.Constraints` が `ConstraintRebuildAroundRowDependentChange` で全部名指しする（live のキーの列集合を含む主キー・一意制約は証明して名指ししない。Oracle〔既定値なしの宣言 `UniqueConstraintComparesPartiallyNullKeys`〕は、構成列が全部 NULL 許容の一意制約を一意制約の追加の証明に使わない）**：名指ししないと、データで文が断られたときに外部キー・主キー・一意制約が知らされずに消えたまま残る（Oracle の ORA-02299 を含む）。→ `src/QuickER.Provider/CLAUDE.sync-keys.md`「既存の行で断られうる文の名指し」
- **長さの上限（`LengthLimits`）を超えうる文は別の種別 `ConstraintRebuildAroundLengthLimit` で、日付の列を持つ表の行を写し直す文（`RevalidatesOnRowCopy`・列の変更と外部キーの追加と主キーの解除）は既存の行で断られうる文として名指しする（MySQL だけ。判定は `Refusals.FindRefusable` の 1 か所）**：名指ししないと、行が無くても 1071・1118 で、日付 0000-00-00 の行があると 1292 で断られ、先に外した外部キー・主キーが知らされずに消えたまま残る。種別を分けないと、列の長さを直せば済む利用者に行を直させる。→ `src/QuickER.Provider/CLAUDE.sync-keys.md`「既存の行で断られうる文の名指し」
- **型の変更が行のある列でも必ず通ると言い切れるかは、既定値なしの宣言 `WidensType` で方言が答え、言い切れない組（知らない型・測っていない組）は断られうる文に数える。足す NOT NULL の列は `FillOfAddedNotNullColumn` が型ごとに答え、使えない日時で埋まる列（MySQL の `timestamp`）は `AddedTimestampMayFillZeroDate` で名指しする**：言い切れない組を通すと、符号・選択肢・時間帯などの変更が行で断られ、外した外部キーが知らされずに消えたまま残る。名指ししないと、既存の行が知らされずに 0000-00-00 になる。→ `src/QuickER.Provider/CLAUDE.sync-keys.md`「型を広げると言い切る証明」「足す NOT NULL の列の埋め方」

#### 選んでいない変更を前提にする項目
- **選んでいない変更を前提にする項目は外して名指しし、依存先を自動で選ばない**：そのまま実行すると存在しない表・列を参照して失敗するか部分的な定義のまま成功する。→ `src/QuickER.Provider/CLAUDE.sync-selection.md`「選んでいない変更を前提にする項目」
- **同期後も残る DB の制約（名前の相手と同じ定義の相手）は `RemainingLiveConstraints` の 1 か所が、図に入らない制約の名前は `ConstraintNameHolders` が答える。名前の範囲はスキーマの中だけで、修飾の無い名前は既定値なしの宣言 `UnqualifiedTableSchema` のスキーマ〔SQL Server は dbo・PostgreSQL は public〕とみなす**：初めの選択と「止まります」の判定が別に求めると答えが割れる。スキーマを比べないと、別のスキーマの同じ名前との重なりで、DB が受ける追加を初めから外し、止まると偽って知らせる。→ `src/QuickER.Provider/CLAUDE.sync-selection.md`「選んでいない変更を前提にする項目」

#### DB が断る変更
- **既定のまま流すと DB が断る追加（名前か定義の重なり・受けない型の組・SET NULL の子の列）は、差分を作った直後の `InitialSelection` が選択を外して理由と待つ相手を付け、待つ相手が全部選ばれたら画面が選ぶ。利用者が外した項目は選ばず、逆向きは作らない**：外さないと、制約を同じ名前で別の表へ移した図を何も触らずに流した同期が必ず止まる。→ `src/QuickER.Provider/CLAUDE.sync-refused.md`「初めの選択（InitialSelection）」
- **外部キーを足す文の型の答えは既定値なしの宣言 `DifferingForeignKeyTypesOnAddition` の 5 つで、外して付け直すのは、受けると後の行を断ることがあるの 2 つだけ**：今の行も断ることがある組まで付け直すと、付け直しが断られて外部キーが消えたまま残る。→ `src/QuickER.Provider/CLAUDE.sync-refused.md`「外部キーを足す文の型の答え」
- **DB が必ず断る変更は計画から外さず、`SyncPlan.RefusedChanges` で名指しして文も流す。答えるのは断ると測った形だけ。暗黙コミットの方言では、断られる文を先頭（外部キーの追加は最後）へ移し、新しい側が必ず断られる作り直しは古い側を外さない（`KeptReplacements`）**：黙って外すと選んだ変更が流れず、移さないか古い側を外すと、止まったときに外した制約が外れたまま残る。測っていない形まで答えると、通る変更を止まると偽る。→ `src/QuickER.Provider/CLAUDE.sync-refused.md`「必ず断られる変更（RefusedChanges）」
- **一緒に選べば通る変更は、計画を作り直して確かめたものだけを `SyncPlanner.ExplainRefusedChanges` が返し、探す手間の上限（時間でなく手間）を超えたら全部を `null`（調べていない）にする。空は調べて無かった**：確かめないと通らないものを勧め、上限が無いと断られる変更の多い同期で確認が出るまでに数十秒掛かり、一部だけを出すと出なかった変更が「無い」と読める。→ `src/QuickER.Provider/CLAUDE.sync-refused.md`「一緒に選べば通る変更（PassingCompanions）」

#### 図に入らない制約に断られる変更
- **図に出ないのに DB に文を断らせる制約（Oracle の無効化された制約・ほかのスキーマの表の外部キー、MySQL のほかのデータベースの表の外部キー）を取込が計画の文脈へ持ち帰り（`UnmodeledConstraints`）、断られる変更を計画から外して名指しする（`ExcludeChangesBlockedByUnmodeledConstraints`）。権限が無くて見えない外部キーは名指しできない**：外さないと、キー・列・表の文が断られ、その前で外した外部キーが知らされずに消えたまま残る。→ `src/QuickER.Provider/CLAUDE.sync-selection.md`「図に入らない制約に断られる変更」

#### 除外の周
- **計画が選んだ項目を外す規則（`SelectionRules` の `Exclude*`）は、どれも同じ形の `SelectionRule` で、規則の表（`SelectionRules.BeforeRounds`・`EachRound`）に並べ、何も外れなくなるまで繰り返す周（`PlanSelection.ExcludeUntilStable`）が表を順に回して取り下げを当てる（当て方は `SelectionWithdrawals.Apply` の 1 か所）。規則は同期後の事実を状態（`SelectionState`）から読んで自分で求め直さず、状態は並びごとに 1 つで、取り下げで並びが変わるたびに周が作り直す。規則の並びは仕様で、規則は周の中からだけ使い、項目を外さずに積む警告（作れる方言の SET NULL）は周の後に、周が止まったときの状態で 1 回だけ決める**：状態を作り直さないと、後ろの規則と周の後の警告が外す前の事実で判定する。周の外で外すと、周の中の判定が外れた項目を選ばれていると数えたまま残り、追加が名指しなしに DB で断られる。周の中で警告だけを積むと、後の周で外れた外部キーの警告が残る。→ `src/QuickER.Provider/CLAUDE.sync-selection.md`「除外の周」
- **制約を外す変更と、同じ制約を作る変更（外部キーは同じ定義・一意制約と主キーは同じ列の集合）の両方を選んだ同期では、片方だけを計画に残さず、残りも外して名指しする。組と列の集合は、除外の周の前の選んだ項目から決める**：前提の欠けなどで作る側だけが外れると、選んだ削除か作り直しが流れて、外部キーか列の値の一意性が DB から消える。周の途中の並びから決めると、既に外れた相手が見えない。→ `src/QuickER.Provider/CLAUDE.sync-selection.md`「外す側と作る側に分かれた変更」

#### 計画の文と由来と対
- **計画（`SyncPlan`）は文（`SyncStep`）の並びを持ち、文は由来と外して付け直す対を持つ。方言ビルダーと入口の検証は文だけを読み、製品のコードは文から差分の項目を作らない。計画器は選択の前半で自分で作った差分の項目に印（`SchemaDiffItem.PlanMark`）を付け、計画・同期スクリプト・警告・画面は印を読まない（読むのは組み立てが項目を文へ写す `SelectedSteps` の 2 か所だけ）**：方言ビルダーが文のほかの形を読むと、計画器の作った文と違う物から SQL を組む経路ができる。印を付け忘れると計画器が足した項目が利用者の選んだ項目に見え、計画・画面が印を読むと印を持たない項目と振る舞いが割れる。→ `src/QuickER.Provider/CLAUDE.sync-plan.md`「計画の文と由来と対」

#### 文を読む方言ビルダー
- **文の型で振り分ける所（`StepSections.SectionOf`・基底と Oracle のビルダーの `AppendStep`・`SqlNameText.PlanNames`）は、セクションに入る文の型の全部を腕に持ち、知らない型は名指しの例外にする**：文の型を足したのに振り分けへ足し忘れると、その文が SQL に出ないか、その名前が検証されない。→ `src/QuickER.Provider/CLAUDE.sync-plan.md`「文を読む方言ビルダー」

#### 逐次 DDL の組み立て
- **計画器の入口（`StepPlanner.Plan`）を呼ぶのは`SyncPlanner.BuildSelected` の 1 か所だけで、逐次 DDL の方言は選択 → 組み立て（`SequentialScheduler`）→ 評価 → 前寄せと取り下げの輪 → 前後の名指し、再構築の方言は選択 → 組み立て〔`TableRebuildScheduler`〕→ 評価で計画を組む。外し直しは、宣言の表（`RebuildDeclarations` の `Require*`）が「選んだ文を流す間、外れていなければならない制約」を答え、付け直せない制約は外さず、同期後に在れば対で付け直す。組み立ては文だけを組み、差分の項目も警告も作らない**：組み立てを変えると同期スクリプトの文の並び・前寄せ・外し直しが黙って変わり、入口をほかの所から呼ぶと製品の計画と別の経路で計画を作る所が増える。表から抜けた宣言は一度も流れず、外れていなければならない制約を外さない計画が DB で断られる。→ `src/QuickER.Provider/CLAUDE.sync-scheduling.md`「逐次 DDL の組み立て」

#### 位置の状態と歩き
- **計画器の位置の状態（`ConstraintState`）は制約を外す・付ける文と表の作成・削除だけを当て（表の作り直しの文は当てず、再構築の方言の計画は歩かない）、逐次 DDL の方言の文の並びを歩いた終わりの状態は同期後に在る制約と合う。必ず断られる文の前寄せ・前後の名指しは文で書き（`Refusals`・`MoveFirst`・`RefusableChangeNaming`）、前寄せの組から一意制約の作り直しを取り下げたら、取り下げた項目を除いて選択からやり直す（`UniqueRebuildWithdrawal`）**：当て方を誤ると身元と残す外部キーが割れて前寄せ・名指しが誤った答えになり、取り下げの後に前寄せだけをやり直すと取り下げる前に決めた警告と外部キーの追加の並びが見直されない（除外の不動点が破れる）。→ `src/QuickER.Provider/CLAUDE.sync-scheduling.md`「位置の状態と歩き」

#### 計画の評価の規則
- **項目を外さずに積む警告は、評価の規則（`AssessmentRules` の `Warn*`）が返し、積む順は規則の表の順、同じ値を重ねるかは警告の種別（`AssessmentRules.Add` の 1 か所）で決まる。規則を呼ぶのは規則の表を流す `AssessmentRules.Assess` だけ。警告の並びは選択の名指し → 評価の規則 → 取り下げの名指し → 断られうる文の前後の名指し（前後の名指しは表に入れない別の関数 `RefusableChangeNaming`）。評価は差分の項目を作らない**：表から抜けた規則は一度も流れず警告が黙って消え、規則を呼ぶ所が増えると同じ警告を 2 回積み、積む順が割れる。一意制約の削除の警告を値で重ねると、Detail が同じ文字列になる別の外部キーの警告が 1 件に畳まれる。→ `src/QuickER.Provider/CLAUDE.sync-scheduling.md`「計画の評価の規則」

#### 構成列の削除と列が残らない表
- **構成列の削除は方言に依らず同じ形で扱い、列が 1 本も残らない表の列の削除は外す**：方言ごとに断られる・黙って消える・縮むと結果が割れる。→ `src/QuickER.Provider/CLAUDE.sync-selection.md`「構成列の削除と列が残らない表」

#### 列の無い表
- **列の無い表は `SqlTableShape` の 1 つの判定で、DDL は入口で図全体を止め、同期は計画が表の追加を外して名指しし、同期スクリプトの入口も断る（5 方言同じ）**：通すと 4 方言が `CREATE TABLE t ( );` の構文エラーで断り、PostgreSQL だけ取り込み直せない表ができる。→ `src/QuickER.Provider/CLAUDE.ddl-names.md`「列の無い表」

#### 型の無い列
- **型の無い列は `SqlColumnTypePresence` の 1 つの判定で、SQLite のほかの 4 方言では、DDL は列を名指しして図全体を止め、同期はその列を書く変更だけを外して名指しし、同期スクリプトの入口も断る（既定値なしの宣言 `AllowsColumnWithoutType`）**：通すと構文エラーで断られ、暗黙コミットの方言では前の文が適用されたまま残る。SQLite まで断ると、書ける図の DDL と同期が止まる。→ `src/QuickER.Provider/CLAUDE.ddl-names.md`「型の無い列」

#### 同じ名前の表と列
- **同じ名前（`SchemaNames` の規則）の表・表の中で同じ名前の列を持つ図は、Model の `DiagramNameDuplicates` の 1 つの判定で、DDL 生成と差分同期の入口（`SchemaDiffService.Compute`）が名指しして図全体を断る（5 方言同じ・DB の側の同じ名前は断らない）**：通すと DDL が同じ表・列を 2 回作って DB に途中で断られ、差分は名前で表を組めずに同じ表の追加を 2 つ出す。→ `src/QuickER.Provider/CLAUDE.ddl-names.md`「同じ名前の表と列」

#### 図の中の制約名の重なり
- **図の 2 つの制約（既定名の主キー・一意制約・外部キー）を DB が同じ名前で持てない組は、式の 1 か所（`ConstraintNameCollisions.Collide`）で決め、DDL は図全体を断り、同期は 2 つ目を必ず断られる変更として名指しする**：通すと 2 つ目の文が DB に断られ、暗黙コミットの方言では前の文が残る。DDL の名前の範囲の宣言が同期の宣言と割れると、断るべき方言で通すか、作れる方言で断る。→ `src/QuickER.Provider/CLAUDE.ddl-names.md`「図の中の制約名の重なり」
- **取込は主キーの実際の名前と、図へ入れなかった制約の名前を計画の文脈へだけ持ち帰り（`required`）、足す制約の名前がその名前と重なる追加を初めから選ばず、選ばれていれば名指しする。主キーの実際の名前は図・差分・DDL へ出さない**：方言が持ち帰りを忘れるか数えないと、暗黙コミットの方言で前の文が適用されたまま名前の重なりで止まる。→ `src/QuickER.Provider/CLAUDE.sync-selection.md`「DB にある制約の名前との重なり」
- **同期は DB にある主キーを、変えても外して付け直しても今の名前のまま付ける（名前を答えるのは `PostSyncPrimaryKeyNames` の 1 か所。既定名は、同期が作る表と主キーの無い表だけ）**：既定名で付け直すと、列の型を変えただけで主キーの名前が変わり、その名前で書いた利用者のスクリプトが止まる。文と名前の重なりの判定が別に決めると、DB が断る組を通す。→ `src/QuickER.Provider/CLAUDE.sync-selection.md`「DB にある制約の名前との重なり」

#### 止まった同期の後の制約
- **外れたままの制約の一覧は `MissingConstraintTracker` だけが、同期の前と読み直した後の DB の差から作り、断られた理由も止まった文も読まない。戻す文は `ConstraintRestorePlans` が、同期が制約を付けるときと同じ文の型で作る**：理由や位置から当てると、知らない断られ方で漏れ、消えた制約に利用者が気づけない。戻す SQL の写しを持つと、同期が付ける制約と違う制約を付ける。→ `src/QuickER.Provider/CLAUDE.sync-restore.md`「外れたままの制約の一覧」「戻す文」

#### セクションの順序
- **同期スクリプトのセクションは固定順で、表の削除を追加より前に置く**：追加が先だと引き継いだ一意制約の名前がぶつかる。→ `src/QuickER.Provider/CLAUDE.sync-plan.md`「セクションの順序」
- **列を消す文は、同じ表の中で計算列を先に、計算列どうしは DB の列順の後ろから並べる（`ColumnDropOrder`）**：図は計算列の式を持たないので、並べないと、式が読む列を計算列より先に消す文を SQLite のほかの 4 方言が断り、暗黙コミットの方言では前の文が適用されたまま残る。→ `src/QuickER.Provider/CLAUDE.sync-plan.md`「セクションの順序」

#### 主キーの列の NULL 許容
- **QuickER.Provider*（取込を除く）は列の NULL 許容の印（`Column.IsNullable`）を直接読まず `ColumnNullability.AllowsNull` を通し、差分・計画・同期スクリプト・DDL の注記は図の主キーの列の印に依らない**：図は主キーの列に印を持てる（図のファイルの手書き）ので、印を読むと同じ実効の図から違う計画を作る（偽の除外・前寄せの漏れ・SQLite の再構築の NULL 許容の列・注記の漏れ）。→ `src/QuickER.Provider/CLAUDE.sync-diff.md`「主キーの列の NULL 許容」

#### 説明の空欄と表せない文字
- **説明の空欄の判定は `DescriptionText` だけ、BMP の外の文字は方言の宣言で扱う**：経路ごとに判定すると適用直後に偽の差分が出る。→ `src/QuickER.Provider/CLAUDE.sync-diff.md`「説明の空欄と表せない文字」

#### 参照アクションの畳み込み
- **方言が表せない参照アクションは比べる前に実効値へ畳む**：取り込み直すたびに作り直しの差分が出る。→ `src/QuickER.Provider/CLAUDE.sync-diff.md`「参照アクションの畳み込み」
- **SET DEFAULT の外部キーの NOT NULL の子の列の警告（SQL Server）は、選んだ外部キーの追加と組み立てが足した付け直しの両方の腕で、子の列の NULL 許容を同期後の値（`PostSyncSchema.AllowsNull`）で読み、DB の既定値（取込の `ColumnDefaults`）のある列は数えない**：図の値で読むと、DB では NOT NULL・図では NULL 許容の列へ、NULL 許容化を選ばずに外部キーだけを足す同期が警告なしに断られ、逆向きでは当てはまらない警告が出る。付け直しの腕が無いと、DB の SET DEFAULT の外部キーの子の列を NOT NULL にする同期の付け直しが Msg 1762 で警告なしに断られる。→ `src/QuickER.Provider/CLAUDE.sync-diff.md`「参照アクションの畳み込み」

#### 計算列と主キーと同じ列集合の一意制約
- **計算列の型の変更の項目と、NULL 許容化だけを外した代わりの項目の列は、`SchemaDiffService.TypeOnlyChangeColumn` だけで作る**：主キーの印を図のまま残すと、図で主キーへ足した計算列の型だけを選ぶ同期で MySQL・PostgreSQL が選んでいない NOT NULL を書く。→ `src/QuickER.Provider/CLAUDE.sync-diff.md`「計算列と主キーと同じ列集合の一意制約」
- **計算列かは DB の列だけで決め（`computed = lcol.IsComputed`）、DB の計算列の NULL 許容は差分に出さず、主キーと同じ列集合の一意制約は持てない方言で比較から外して DDL で省く**：比べると意味のない ALTER COLUMN や永久に消えない差分が出る。図の印でも計算列とみなすと、図でだけ計算列にした列（DDL は普通の列として作る）の型と NULL 許容が同期できない。→ `src/QuickER.Provider/CLAUDE.sync-diff.md`「計算列と主キーと同じ列集合の一意制約」

#### 列の変更が保つ属性
- **列の変更は図に無い列属性をカタログから読み直して保ち、既定値のある列の型の種類の変更は警告する**：保たないと照合順序・既定値・生成列の式が黙って消える。→ `src/QuickER.Provider/CLAUDE.sync-diff.md`「列の変更が保つ属性」

#### テーブル再構築の合成
- **テーブル再構築の合成（`TableRebuildSynthesis.Synthesize`）を呼ぶのは再構築の方言の組み立て（`TableRebuildScheduler`）の 1 か所で、解決できない項目は畳まずに残し、作り直す理由になる項目が 1 つも解決できない表は作り直さない。どの表を作り直すかの判定は入口 `TableRebuildSynthesis.RebuiltTables` と共有する**：畳んだ項目がセクションに二重に残り、解決できない項目が何も変えずに成功扱いになり、作り直す理由の無い表で何も変えない再構築が走る。判定を写すと、スクリプトは作り直すのに判定器が列の追加の文で試す（またはその逆の）食い違いが残る。→ `src/QuickER.Provider/CLAUDE.table-rebuild.md`「テーブル再構築の合成」
- **SQLite の再構築の合成は live の列オブジェクトを保ち、失う属性を警告し、写す列が無くても行を保つ。取込が捨てた物（`SchemaImportWarningKinds.RebuildLosesTableContent` が真の取込警告）のある表は作り直さず、作り直す項目を外して名指しする**：図の列へ差し替えると一意制約が消え主キーの順序が変わり、捨てた物のある表を作り直すとその列・外部キーがデータごと黙って消える。→ `src/QuickER.Provider/CLAUDE.table-rebuild.md`「テーブル再構築の合成」

#### 論理の制約と差分
- **DDL と差分は論理の制約（`IsLogical`）を除いた DB の図（`LogicalConstraints.ForDatabase`）を入口の 3 か所で作って下流へ渡し、論理の制約と同じ列の DB の制約の削除は作り直しへ畳んだ後に外す（`LogicalConstraintDrops`）。取込のマージは印を運ばない取込で現在の図の論理の制約を保つ**：下流で印を読むと経路ごとに写しができ、畳む前に外すと作り直しの追加だけが残って同じ名前で断られ、マージが保たないと取り込み直すたびに論理の制約が本物に戻って DB に作られる。→ `src/QuickER.Provider/CLAUDE.sync-diff.md`「論理の制約と差分」

#### 同期の総当たりと期待の行
- **同期計画の単体テストと実 DB の同期の統合テストは、期待の行（`SyncPlanExpectationRows.*.cs`）と同期計画の総当たりへ寄せる**：行の書き方と照合の仕組みは `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「期待の行と実 DB の段」にある。→ `src/QuickER.Provider/CLAUDE.sync-plan.md`「同期の総当たりと期待の行」
