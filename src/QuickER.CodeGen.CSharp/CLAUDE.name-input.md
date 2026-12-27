# QuickER.CodeGen.CSharp の詳細：名前の入力の判定

索引は `src/QuickER.CodeGen.CSharp/CLAUDE.md`。このファイルは自動では読まれない。
生成が名前を断る側の規則（型名・メンバー名のぶつかり）は `src/QuickER.CodeGen.CSharp/CLAUDE.names.md`。

## 名前の入力の判定（NameInputRules）

手で入力した名前（表・列・一意制約・外部キー）を受け付けるかは `NameInputRules.Find` / `FindAll` だけが決める。対象 DBMS にも生成の設定にも依らない 1 つの一覧で、後から対象 DBMS や設定を変えても、入力で通した名前が使えなくならない。
CodeGen.CSharp に置くのは、C# の名前のぶつかりを生成器と同じ部品で判定するため（Gui と Mcp.Tools はどちらもこのプロジェクトを参照する）。

- 理由は `NameInputRefusalReason`（並びは、理由が複数あるときに知らせる順）。理由ごとの判定は、それぞれの正本を呼ぶだけで写しを置かない
  - 空・片側が空・置けない文字：`NameRefusals`（Model）。前から空だった部分は理由にしない（`NameInputChange.OldName` を使うのはここだけ）
  - 同じ名前：`SchemaNames`（Model）
  - 長さ・MySQL のファイル名・基本多言語面の外の文字：`PortableNameLimits`（Dialects）
  - 双方向同期の補助の表の前置き：`SyncAuxiliaryNames`（Dialects）。表の部分だけを見て、列は見ない
  - 制約名の重なりと主キーの既定名の重なり：`ConstraintNames.CollectHolders`（Model）。表の名前と制約の名前の、どちらを後に付けても同じ一覧と比べる。主キーの既定名は、表が主キーを持つかを見ない（後から主キーを付けても、名前は入力し直さない）。制約の名前は、名前を付ける前の図と比べる（付けた後の図では、名前の無い制約の既定名がずれて、名前を奪ったことが見えない）
  - 生成する C# の名前：`GeneratedNameConflicts`（下の節）
- **入力した名前が関わる理由だけを返す**。取り込んだ名前どうしのぶつかりが図にあっても、関わらない名前の入力は止めない
  - 取り込んだ名前を変えるときは、新しい名前を手入力と同じ規則で全部見る（前の名前が当たっていたかは問わない）
- 複数の名前を一度に変えるときは、全部を入れた後の図だけを見る。途中の形を見ると、2 つの名前を入れ替える一括を断る
- DB とファイルから取り込んだ名前・保存済みの図の名前は、この判定を通さない。DDL・同期・C# 生成の入口の検査は、そうした名前のために残す
- リレーションを引く・消す、外部キーの列を消す操作は、名前を入力しないのにナビゲーションの名前を変え、列とぶつかることがある。この判定は断らず、知らせる（下の節）

### 入口

- 名前を入力する入口の一覧は `NameInputEntrances`（tests の `TestSupport`）：画面の名前の欄 4 つ・検索の置換（1 件ずつと一括）・ツールの名前を書く引数 6 つ
  - 名前を変えるときは `FindForRename`・一括は `FindForRenames`、足すときは `FindForNewTable`・`FindForNewColumn`・`FindForNewUniqueConstraint`・`FindForNewRelationship`。図に依らない理由だけを先に見るのは `FindByNameAlone`（一括の置換の一覧）
  - 両ツールホストは `ToolNameInputs` だけを通す。綴りの変わらない名前の指定は断らない（使えない名前を取り込んだ要素の、ほかの項目を変えられる）
  - 空の必須の引数と、引数に置けない文字は、ツールの引数の検査が先に自分の文で断る
- 断る文は `NameInputMessages` の 1 組（英語と日本語の resx）。画面は表示の言語、ツールは英語。ツールの文は引数の名前と、省く・空にするという直し方を添える
- 画面の欄は、断ったら元の名前へ戻してステータスバーに出し、履歴にも未保存の印にも残さない。ViewModel の `ApplyTableName`・`ApplyName`・`ApplyConstraintName` は判定を通さないので、呼んでよいのは欄の設定口・Undo / Redo・一括の置換・一意制約の再定義だけ
- QuickER が付ける名前も同じ判定を通す。新しい表は使える `NewTable`・`NewTable2`…、複製と貼り付けは `CopyNames` が `{元}_Copy`（長さに収まるまで元を切り、ぶつかれば番号）を選ぶ
- 一括の置換は、選んだ行を全部当てた図で判定し、断られた行を外して繰り返す。断られた行をまた選べるかは 1 行ずつ足して見直す（30 行を超えたら見直さず、選んだときに判定する）
- ガード：`NameInputEntranceTests`（`Entrances_RefuseForEveryReason`＝入口 × 理由の全部で同じ文で断り図が変わらない・似た形の使える名前は通る／`Entrances_MatchPanelSettersAndToolArguments`＝入口の一覧が画面の設定口とツールの引数の全部と一致／`ImportedName_DoesNotBlockEdits`／`Cases_RefuseForEveryReasonSomewhere`）・`rule:view-model-name-apply-calls`・`NameReplacementTests`・`UndoOperationTests`（行 `name-refused-*`・`name-refusal-*`・`replace-one-refused-*`・`entity-duplicate-*`）

## リレーションが起こすぶつかりの知らせ（RelationshipNameNotes）

リレーションを引く・消す・種類や列ペアを変える操作と、外部キーの列を消す操作は断らずに通し、その操作で新しくできた、生成が断る名前のぶつかりを知らせる。

- 変更の前後の控え（`RelationshipNameSnapshot`）を比べ、前からあったぶつかりは繰り返さない。1 つの原因がプロパティとそのバッキングフィールドの 2 つのぶつかりになるので、出どころの組ごとに 1 つだけ知らせる
- 画面は履歴の世代ごとに見る（入口ごとに数えない）。Undo・Redo でぶつかりが戻ったときも知らせ、図を丸ごと置き換えたときは知らせずに控え直す。名前とリレーションの変わらない編集では図の判定を流さない
- 両ツールホストは、振り分けの外側（MCP は `Mutate`・内蔵チャットは `Execute`）で同じ関数を通し、英語の注意文を添える
- ガード：`UndoOperationTests` と `ToolScenarioTests` の行 `relationship-name-clash-*`

## 図のぶつかりの集め方（GeneratedNameConflicts）

生成が断る C# の名前のぶつかりを、図だけから集める。生成器はこれを通さずに自分の検査で断る。どちらも同じ部品（`GeneratedTypeNames.Analyze`・`GeneratedMemberNames`・`ResolveNavigationNames`）を通し、違うのは条件の扱いだけ。列のプロパティどうしの重なりは、生成器が先に別の検査（`ColumnPropertyNameCollisions`）で名指しするが、ここではメンバー名の重なりが同じ組を拾うので別に見ない。

- 条件つきの名前（一意制約・子の一覧・1 つだけの親・表の説明・Repository・同期の記述子）は、条件が全部成り立つとみなす（`EditModelFixedMemberConditions.All`）。条件を見ると、入力で通した名前を、後から一意制約を足した図で生成が断る
- 生成が警告だけで通すぶつかり（DbSet の名前・`display_name`・大文字小文字だけ違う値オブジェクトの型）は集めない
- **メンバー名の列挙は `GeneratedMemberNames` の 1 か所**。生成器は構築済みのモデルから、`GeneratedNameConflicts` は図から、同じ関数へメンバーを渡す。写すと、テンプレートへメンバーを足したときに片方だけが取り残され、入力で通した名前を生成が断る
- **入力した名前が関わるかは、その名前をどれともぶつからない名前へ置き換えた図で、ぶつかりが消えるかで決める**。ナビゲーションの名前は、相手の表の名前・外部キーの列の名前・リレーションの本数で変わるので、ぶつかった名前から出どころを辿る計算では決まらない
  - ぶつかりが同じかは、種類・範囲の表・生成する名前・出どころの Id の組で比べる（`IsSameAs`）
  - 一括で変えた名前のうちどれのせいかは、出どころそのものの要素と、その 1 つだけを置き換えると消えるリレーションの端の要素
- ガード：`CodegenConfig/FixedNames`
  - `FixedNameInputTests.Names_MatchGeneration`：総当たりの表・列・ナビゲーションの組の全部で「どれかの構成で生成が断る」と「入力で断る」が 2 方向に一致する。名簿に名前が増えて追従しなければ赤
  - `FixedNameInputTests.ResultTypes_MatchGeneration`・`FixedNameInputTests.Combinations_MatchGeneration`：射影の結果型との重なりと、docs の「組み合わせで断る名前」の例
  - `FixedNameInputTests.Scene_MatchesExpectation`（`NameInputScenes` の行）：C# と無関係の理由とその境目・取り込んだぶつかり・一括・リレーションを通して決まる名前。どの行も 5 つの対象 DBMS で同じ答えになる
  - 生成が断るのに入力では断らないと宣言してよいのは、リレーションの側の操作で起きる重なりと、取り込んだ名前の 2 つだけ
