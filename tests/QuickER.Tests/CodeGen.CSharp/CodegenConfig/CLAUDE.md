# CodegenConfig（生成の構成のエンジン）

`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/` の総当たり 2 つ（`ColumnRoles/`＝列の型 × 列の役割、`FixedNames/`＝名前 × 名前の出どころ）と、値の表 2 つ（`DecimalRanges/`・`JsonRoundTrips/`）の規則。
網羅の配列（Errors・Success）と決まった行（`Cases/`）の作り、作らない形の宣言・次元表は `tests/QuickER.Tests/TestSupport/CLAUDE.dimensions.md`、`ColumnRoles` の組を保存先で動かす段は `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.shape-matrix.md`「列の型 × 列の役割を動かす段」にある。

## 2 つの総当たりの共通の決まり

- 期待は 1 つ：宣言した組だけを生成が断り、ほかの組は全部コンパイルが通る。「断るかコンパイルできる」を期待にしない（使えるはずの名前や型を断る誤りが緑になる）。
- 断る組の宣言（`ColumnRoleRefusals`・`FixedNameRefusals`）：
  - 当たる組の条件・診断の種類（resx のキー）・断るのが正しい理由・根拠の節を書く。
  - 2 方向に照合する。宣言に無い組を断っても、宣言した組が通っても、1 組にも当たらない宣言が残っても赤。
  - 製品の判定の関数（`IsReserved` など）を呼ばず、組の条件を手で書く。判定をそのまま期待に使うと、判定の誤りが期待にも写る。例外は射影の結果型で、名簿の集合をそのまま使う。名簿が広すぎる分は、受け入れた差の一覧 `FixedNameNeedlessRefusals` に理由つきで載せ、生成物が型引数の無い単純名で書く型との差と 2 方向に照合する（増えても減っても赤）。
  - 断りすぎは宣言に書かない。既知の失敗に載せる。
- 既知の失敗（`ColumnRoleKnownFailures`・`FixedNameKnownFailures`）：
  - 原因ごとに 1 項目で書く（指摘の番号・直す区切り・失敗の段・当たる組の条件・失敗の文の断片）。組 1 つずつの項目へ展開して照合する。
  - 当たる組のどれか 1 つでも失敗しなくなれば赤、条件に入らない組の失敗と、断片の違う失敗も赤。断片は UI カルチャに依らない部分だけを書く。
  - どの原因も普段の組の 1 つ以上に当てる（夜間だけに隠さない）。
  - 直した区切りが項目を消す。一部の組だけが直ったら、条件を狭めて残りの組を書く。広げて緑にしない（別の原因を同じ番号へ吸い込む）。
- 組は間引かない。普段の実行が組の全部を流し、時間は行をクラスへ分けて並列で縮める（xUnit は同じクラスの Theory の行を並列に流さない）。クラスの和が組とちょうど一致することは表のガードが確かめる。夜間は、普段の構成に無い選び方を足す（`QUICKER_COLUMN_ROLE_NIGHTLY_CELLS`・`QUICKER_FIXED_NAME_NIGHTLY_ROWS`）。
- 名簿・型マッパーを読む表と既知の失敗は、行を流すときに組む（`Lazy`。テストの型の静的な初期化で製品の振る舞いを走らせない）。

## 列の型 × 列の役割（ColumnRoles）

1 組 1 図で生成し、コンパイルし、図の方言のプロバイダで EF Core のモデルを接続なしに組む。1 つの図へまとめると、1 組のコンパイルエラーかモデルの例外が残りの組の結果を隠す。

- 型の水準を足すとき：`ColumnRoleGrid.Types` に、型マッパーが返す C# の型の種類と、方言ごとの綴りを足す。先頭の綴りを普段の実行で使う。
  - 水準は手で書いた値で、5 方言の型マッパーが返す種類の全部と 2 方向に照合する。マッパーが新しい型を返すと、足すまで赤。
  - 保存先で動かす段の値の表 `ColumnTypeRoleValues` にも、互いに違う値を足す。
- 役割の水準を足すとき：`ColumnRoleGrid.Roles` に足す。1 つの列が 2 つの役割を持つ形（採番で一意で参照される、など）と、同じ表の別の列が役割を持つ形は、別の水準にする。
- 同期の構成（`Sync`・`SyncValueObjects`）は、記述子が変わる組（`ColumnRoleGrid.AffectsSync`＝主キーになる役割と、除外した無制限バイナリの、DB が値を作る役割と対照の `plain`）だけを流す。EF Core と同じ出力に入れられないので、モデルの代わりに、記述子の `FormatKey`・`ParseKey` で型ごとの見本の値（`CodegenProbe.SyncKeyText`）が往復することと、無制限バイナリの運ぶ列の一覧・取得の文を見る。
  - 型の水準を足したら、見本の値も足す（無ければ赤）。
  - 値オブジェクトの構成は夜間に流す。キーの式は C# の型だけで決まるので、方言の綴りの全部は流さない。代表の綴りを同期の 2 方言が違う型と読む型には、`SyncSpelling` に同じ型と読む綴りを書く。1 つの保存先で動かす段は同期の構成を使わない（`ColumnRoleGrid.Regular`・`Nightly` に入れず、`RegularWithSync`・`NightlyWithSync` に入れる）。
- 外す組（`ColumnRoleGrid.ExclusionOf`）は、どの方言の図でも起こらない組だけ。生成が断る組と今は動かない組は外さず、断る組の宣言と既知の失敗に載せる。
- ガード：`ColumnRoleGridTests`（水準・網羅・分け方・宣言の空振り）・`ColumnRoleTests`・`ColumnRoleNightlyTests`（組の全部）・`CodegenConfig/ColumnRoles`。型マッパーに型を足すと赤になることを確かめた。

## 名前 × 出どころ（FixedNames）

利用者の書いた名前が、生成コードが宣言する名前・単純名で使う名前とぶつかるかを、名前を置ける出どころ（列・表・3 種類のナビゲーション・名前付きクエリのパラメータ・射影の結果型とそのフィールド）の全部で照らす。

- 名前は手で並べず、`FixedNameLevels` が名簿（`GeneratedFixedTypeNames` など）と反射から集める。名簿に名前が増えれば組も増え、使えない列名・表名が増えたら赤になって判断を求める。名簿に無い特別な綴り（文脈キーワード・名前空間の先頭・rowid の別名など）だけを `FixedNameGroup.Special` に手で足す。
- 名簿の名前は、そのままと、派生名の型紙（`{0}Value`・`{0}Entity` など）に当てはまる語幹の両方で置く。語幹の列は、名前そのものの列と別の表に置く（同じ表に並べると、名前そのものの列が型を隠し、固定のメンバーが語幹の値オブジェクトを隠す誤りが見えない）。生成器が新しい派生名を作るようになったら型紙を足す（`FixedNameGridTests.Templates_MatchOutput` が、型紙と全部の構成の生成物の宣言を照合する）。
- 出どころを足すとき：`FixedNameSource` と、1 つの図にまとめる組 `FixedNameSheet` に足し、図の作り方を `FixedNameGrid` に書く。
- 構成（`FixedNameConfig`）は、生成物に現れる名前を変えるものだけを軸にする。リモート・OpenAPI・インメモリなど、足しても名前が減らない生成はどの構成でも有効にする。外すと、その出力だけが使う単純名（`_11_OpenApi.scriban` の `System` など）を隠す形が緑のまま残る。
  - 図の方言は SQL Server と PostgreSQL の 2 つ。型マッパーが返す C# の型のうち SQL Server に無いのは、PostgreSQL の配列・`IPAddress`・`IPNetwork` と、MySQL の符号なしの整数・`sbyte`（C# の予約語で書くので隠れない）だけ。残りの方言の図が新しい名前を書かせないことは `FixedNameHidingTests.Grid_CoversEveryColumnType` が 5 方言で確かめる。
- どの図にも入れる表（`FixedNameContext`）は、列とキーの型ごとに 1 つずつ置く。生成コードは型ごとに違う型の名前（`DateTimeOffset`・`TimeSpan` など）を書くので、型を置かないと、その名前を隠す形が緑のまま残る。
  - 型が同じでも書く式が分かれる形（NULL を許す・許さない行バージョン、NULL を許さない無制限バイナリ、論理の一意制約）も置く。式の片方だけが修飾を忘れても、もう片方の行は緑のままになる。
  - 値オブジェクトの型は、別の列から作るメンバーとも同じ名前になる（`zstamp_value` の `BindingZstampValue` と、`binding_zstamp` の値オブジェクト）。
- パラメータは、比較・リスト（IN）・OR 群の 3 つの形（`FixedNameParameterShape`）で置く。局所変数を作る経路が形ごとに違う。
- 図の名前が型を隠しうる場所は、手で並べず生成物の意味モデルから集める（`FixedNameHiding`）。
  - 図から決まる名前のメンバーを持つクラスの全部と、その中で式に単純名で書く型を、`FixedNameHidingTests` の一覧と 2 方向に照合する。隠しうる型の無いクラス（Repository など）も空の行で載せる。
  - 一覧に型を足すときは、同じ名前のメンバーがあるときに修飾して書くようにする。一覧の型は、どれも総当たりが試す名前に入っていなければ赤。
  - Mapper は図の名前のメンバーを持たないので、一覧に現れない。
- 利用者の名前空間の途中の語（`Sample.System.Domain`）も、修飾名の先頭を隠す。`FixedNameNamespaces` が全部の構成で照らし、`global::` の無い修飾名の先頭の語は `FixedNameHidingTests.Qualifiers_MatchOutput` が照合する。
- 出力の分け方は `FixedNameLayouts` が軸にする（既定の名前空間の分割・個別に指定した分割・層別・2 方言の Repository をルートの外に置く 1 ファイル）。総当たりの本体は名前空間が 1 つの 1 ファイルだけで、名前空間が分かれて初めて起きる 2 つの誤り（隠れる型に付ける名前空間の間違い・`using` で取り込む型どうしの重なり）が見えない。
  - 流す名前は 3 つ：隠しうる型の一覧（`FixedNameHidingTests.HideableNames`）・値オブジェクトの型・生成物の `using` が取り込む型の全部（`FixedNameUsingOverlap` が意味モデルから集める）。残りの名前が重ならないことは `FixedNameUsingOverlapTests` が、図の型を取り込んで使う所の全部から計算して確かめる。
- 図の名前から作るメンバーが、図から決まる型（エンティティ・値オブジェクト）を隠す形は、型紙どうしの重なりを `FixedNameTemplateOverlaps` が計算し、全部の構成と分け方で流す（表 `binding_x` の列 `x_entity` は、入力欄 `BindingXEntity` が表のエンティティの型を隠す）。
- 図から決まる型と同じ名前の名前空間は `FixedNameNamespaceTypes` が、構成 × 語の置き場所 × 型の全部で流す。生成が断る組と、コンパイルできない組が、ちょうど一致することを見る。
  - 断った組は、仮の語（`Placeholder`）で生成した物の語だけを型の名前へ書き換えてコンパイルし、確かにコンパイルできないことを確かめる。射影の結果型は、型と名前空間の 2 重の宣言（CS0101）になる組だけを断ってよい（書き方で避けられる形を断ると赤）。
  - 名前空間を決める設定か出力の分け方を足したら、`Places` に置き場所を足す。型は生成物から集めるので、手で足さない。
  - 時間がかかるので、行を 4 つのクラスへ分ける。クラスの和が行とちょうど一致することは `FixedNameNamespaceTypeTests.Classes_CoverEveryRow` が確かめる。
- 射影の結果型に使えない名前空間の語（`QueryDefinitionRules` が断る）は、`FixedNameContractNamespaceTests` がコンパイラの答えから集めた語と 2 方向に照合する。クエリを定義する入口が同じ語を断ることは `FixedNameNamespaceEntryTests` が見る。
- 名前がぶつかるときに断らず名前を変えるもの（DbSet）は、変えた後の名前と警告を `CodegenCases.RenamedMembers.cs` の行で照らす。総当たりはコンパイルできることだけを見る。
- 名前は 1 つの図にまとめて流し、失敗したら半分ずつに分けて 1 件まで絞る。診断が名指した組は 1 件だけの図で生成し直し、名前どうしのぶつかりを、その名前の失敗に数えない。既知の失敗の組はまとめた図に入れず、1 件ずつ流す（ほかの名前の失敗を隠さない）。
- 名前の入力の判定（`NameInputRules`）との照合は `FixedNameInputs`。期待は、生成と照合済みの宣言（`FixedNameRefusals` と docs の「組み合わせで断る名前」の表）から取り、製品の判定から取らない。
  - 総当たりの図の表は親を 2 つ以上持つので、親が 1 つだけの表でだけ断る `parent_model` は宣言に現れない。`FixedNameInputs.IsRefusedWithSingleParent` に書き、その形の図を生成へ流して確かめる。
  - 名前 1 つを空いた図に置く形で作れないもの（C# と無関係の理由・図に前からあるぶつかり・一括・リレーションを通して決まる名前）は `NameInputScenes` に行を足す。行は、生成が断るかも書く。生成が断るのに期待が空の行は、リレーションの側の操作で起きる重なりと、取り込んだ名前だけに置く。
- 生成とコンパイルだけでは見えない rowid の別名（`rowid`・`oid`・`_rowid_`）の列は、SQLite で無制限バイナリの読み書きを動かす（`FixedNameRowIdTests`）。
- `this.` の無い呼び出し（クエリの本体の `Query()` など）を利用者の名前が隠す誤りは、`CodegenCaseTests` の決まった行では見つからず、この総当たりが見つける。
- ガード：`FixedNameGridTests`（名簿・型紙・網羅・分け方・宣言の空振り）・`FixedNameHidingTests`（隠しうる型・修飾名の先頭・列の型の全部）・`FixedNameNamespaceTests`・`FixedNameLayoutGuardTests`・`FixedNameLayout{Split,SplitNamed,Layered,TwoDialects}Tests`（名前空間の分かれる出力）・`FixedNameUsingOverlapTests`（取り込む型の重なり）・`FixedNameTemplateOverlapTests`（図から決まる型とメンバーの重なり）・`FixedNameNamespaceType{,Remote,RemoteSplit,Sync,SyncSplit}Tests`（型と同じ名前の名前空間）・`FixedNameContractNamespaceTests`・`FixedNameNamespaceEntryTests`（結果型に使えない語）・`FixedNameTests`・`FixedNameInputTests`（入力の判定との照合）・`FixedNameRowIdTests`・`FixedNameNightlyTests`（組の全部）・`CodegenConfig/FixedNames`。名簿に名前を足すこと、クエリの本体の `this.` を外すこと、隠しうる型の一覧から型を外すことで赤になることを確かめた。

## 値の表（DecimalRanges・JsonRoundTrips）

総当たりは生成とコンパイルまでで、値を渡さない。生成物を動かして初めて見える 2 つの約束を、図 1 つに列の水準を並べて流す。

- `DecimalRanges/`：精度とスケールの関係（スケール 0・精度より小さい・等しい・大きい・decimal で表せないほど大きい）。値オブジェクトの検証・OpenAPI の説明書の範囲・インメモリの見本の値の 3 か所が、手で書いた同じ範囲に収まることと、EF Core のモデルが図と同じ桁数を宣言することを見る。スケールが精度より大きい宣言を受けない SQL Server と MySQL は流さない。
- `JsonRoundTrips/`：列の型の全部 × 値の形。エンティティの写し（`Clone`）とリモートの通信が、書いた値と同じ値を返すことを見る。
  - 期待は、同じ値か、値ごとに宣言した断り方（`Refusal`・`CloneRefusal`）だけ。値が黙って変わる形は、既知の失敗（`Today` と、直す区切り `FixedIn`）に載せる。直ったら消す。
  - `ColumnRoleGrid.Types` に型の水準を足すと、値を足すまで赤になる。
- ガード：`DecimalRangeTests`・`JsonRoundTripTests`。
