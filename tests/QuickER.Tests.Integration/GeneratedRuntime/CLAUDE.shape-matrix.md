# GeneratedRuntime の詳細：ランタイムテストの形と行列

索引は `tests/QuickER.Tests.Integration/GeneratedRuntime/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## ランタイムテストの形

- 生成コードのランタイムテストは「共通基底 1＋バックエンド派生 N＋派生固有 Fact」に揃える。
  - バックエンド非依存のシナリオは基底の `[Fact]` が持つ。派生はリポジトリ生成・シード・「他者による更新」の作り方だけを差し込む。
  - 基底は `SaveHookRuntimeTestsBase` / `ConcurrencyRuntimeTestsBase<TEntity, TConflictException>` / `NamedQueryRuntimeTestsBase` / `UniquenessCheckRuntimeTestsBase<TOrder>`。
  - 楽観排他のリモートの派生は中間基底 `ConcurrencyRemoteRuntimeTestsBase<TEntity, TConflictException>` を通す。Kestrel とクライアントの生成・破棄を 1 か所に持つ。版は応答の列の値だけが運ぶので、基底の版の書き戻しのシナリオ（テスト 1・10・11）がそのまま列の値の経路の守りになる（`src/QuickER.Runtime.AspNetCore/CLAUDE.md`「保存の応答は列の値を運び位置で突き合わせる」）。
- 生成物はフィクスチャごとに別 namespace へ出る。`SaveConflictException` も `ConcurrencyMode` も `OrderEntity` も基底からは名指しできない。
  - エンティティ型・競合例外型だけを型引数で受け、値の読み書きは派生のアダプタへ委ねる。VO 有効の図と無効の図が同じシナリオを共有できる。
- バックエンドによって存在しない面（リモートの `Query()`・インメモリの生 SQL）は、条件スキップでなくサブクラス階層で分ける（スキップ 0 の原則）。
  - `NamedQueryRawSqlRuntimeTestsBase` / `UniquenessCheckLocalRuntimeTestsBase<TOrder>`。
- 新しいバックエンドを足すときは派生を 1 つ書くだけで、全共通シナリオが自動的に掛かる。機能×実装の網に穴が開かない。

## 機能 × 実装先の行列

生成コードのランタイムのテストを「機能 × 実装先」の行列として宣言し、照合し、生成物 `runtime-matrix.md`（このフォルダ・手で直さない・eol=lf）として固定する。空欄はバグの保管庫なので、宣言しない限り赤になる網にする。

- 実装先の正本は `RuntimeTarget`（`tests/QuickER.Tests/TestSupport/RuntimeTargets.cs`・WPF 非依存で Integration へ Compile のリンク）の 9 値：`AdoSqlServer`・`AdoSqlite`・`EfCoreSqlServer`・`EfCoreSqlite`・`EfCorePostgreSql`・`EfCoreMySql`・`EfCoreOracle`・`InMemory`・`Remote`。`Ado`＝QuickER 版 Repository（ADO.NET を直接使う生成の実装）。
  - 方言の付いた値の集合は製品の正本と一対一（QuickER 版＝`CodeGenerationOptions.SupportedRepositoryDialects`・EF Core 版＝`DialectNames.All`。`RuntimeTargets.ProductProblems`）。製品が方言を足すと、値を足すまで赤になる。
- 担当の宣言：テストのクラスに `[RuntimeCell(RuntimeFeatures.X, RuntimeTarget.Y)]`（複数可・`Inherited = false`）。機能の名前は `RuntimeFeatures` の定数。
  - リモートの担当は、HTTP クライアントの裏のサーバーの実装先を `Server = RuntimeTarget.Z` か `ServerNone = true`（リポジトリを持たない転送だけのスタブ・HTTP を使わない検査）のちょうど一方で名乗る。リモート以外はどちらも書かない。
- 実装先を 1 つのテストの中で比べるエンジンは属性を手で並べず、エンジンの実装先の軸から導く（`RuntimeMatrixEngines`）。
  - 実装先の一致（`BackendParityRuntimeTests`）：軸のアダプタ `ParityBackendAdapter` が実装先とサーバーを持ち、登録（機能・シナリオの群）の群のシナリオが流れる実装先の和を担当にする。比べる相手として流れるだけの実装先を数えないときは登録の `Engine` で絞る（EF Core の実行戦略）。
  - 簡易 DSL の総当たり（`NamedQueryDslConditionFuzzSqlServerRuntimeTests`）：構成の方言と実装先の軸の名前（`DslFuzzBackends`）から実装先を引く（`RuntimeMatrixEngines.DslTarget`）。
  - 軸を持たないエンジンの派生（`TranslatorParity*`・`BackendParitySqlServerRuntimeTests`）は普通のクラスと同じく属性で書く。
- 担当でないセルは行の表 `RuntimeMatrixRows` にだけ宣言する（担当は書かない）。種類は 3 つ。
  - 空き（`Gap`）：まだ検証していない。直す区切りの名前が必須（決まっていなければ `RuntimeMatrixRows.Trigger`＝きっかけ待ち）。
  - 割り切り（`Accepted`）：意図して検証しない。根拠（`リポジトリの相対パス「見出し」`）が必須で、docs か CLAUDE.md の見出しの実在を照合する。根拠の無い「代表させている」は空きにする。
  - 非該当（`NotApplicable`）：その組み合わせが原理的に成り立たない。
  - リモートの担当のうち、まだ流していないサーバーは `MissingServers`（理由・区切り）に書く（今は 1 件＝CrudParity の QuickER 版 SQL Server。CRUD の照合のシナリオの群は RemoteServiceFixture〔SQLite 方言だけ〕に固定のため）。担当のサーバーに現れたら赤になるので消す。
- 担当のセルの中の作らない形：生成器の作らない形の宣言のうち、入力が行列の担当へ渡るもの（宣言の `Matrix` が `NotGeneratedMatrix.Runtime`）は、形ごとに守りを外すセル（`NotGeneratedShape.Cells`＝機能と `RuntimeTarget` の名前）を書く（書き方と、セルを外さない形の理由は `tests/QuickER.Tests/TestSupport/CLAUDE.md`「作らない形の宣言」）。
  - 生成物は、そのセルを「担当（作らない形 n）」（そのうち Pending があれば「担当（作らない形 n・Pending m）」・リモートは「担当（サーバー：…／作らない形 n）」）と書き、詳細の節に形の名前（`生成器/Id`）と種類（Pending は直す区切り）を並べる。担当と書いたセルが、生成器が作らない形のぶんだけ守りの外にあることを、行列を読む人に見せるため。
  - 末尾の節「方針で作らない形」は、方針（`NotGeneratedPolicies`）ごとに、方針で作らない形と、方針の区切りを持つ分岐の軸の台帳の Pending（`BranchAxisLedgerChecks.NamedReasons` の置き場所）を並べる。
- 照合（`RuntimeTestMatrixTests`）：
  - どの機能 × どの実装先も、担当か宣言のちょうど一方（両方なら「埋まったので宣言を消す」、どちらも無ければ「担当も宣言も無い」で名指し）。実装先を足すと全機能のその列が赤になる。
  - 走査の規約（`RuntimeMatrix` の remarks・このフォルダの名前空間の全部と、`QuickER.Tests.Generated…` の `*RuntimeTests`）に合うクラスは、どれも属性を持つかエンジンの登録にある。担当の機能は行の表にある。リモートのサーバーの名乗り方。
  - 宣言の理由は具体的に書く（`FactorInventoryGuard.IsVagueReason`）。空きは区切り、割り切りは根拠を必ず持ち、ほかの種類は持たない。
  - 作らない形の宣言が外すセルは担当のセル（`RuntimeMatrix.NotGeneratedProblems`）：機能が行の表にあり、実装先が `RuntimeTarget` の名前に序数で一致し（数字の綴りを受けない）、宣言のセルでなく担当がある。担当でないセルを指す形は、守りを外すと書いたのに守っていないセルを指して黙って意味を失うので、名指しして外させる。
  - 成り立つセル（担当・空き・割り切り）のうち担当が過半。非該当は分母に入れない（EF Core を方言ごとに分けると非該当の列が増え、網の質と関係なく割れるため）。
  - 行列の生成物は宣言から作り直した内容と同じ（`RuntimeTestMatrixTests.RuntimeMatrixDrift_MatchesRecord`・`GeneratedTextFile.Verify`）。書き直しは `QUICKER_REGEN_FIXTURES` を立てて `FullyQualifiedName~RuntimeMatrixDrift`（ルートの CLAUDE.md の書き直しの段のコマンドを Integration に向けても書き直される）。
  - 照合の関数の自己検査は `RuntimeTestMatrixTests.Checks_NameEveryProblemShape`（合成の宣言で問題の形を 1 つずつ名指しする。作らない形のセルの 4 つの問題と行列の外の宣言を見ないこと、描画の「担当（作らない形 1・Pending 1）」・詳細の形の名前・方針の節の形と台帳の Pending も含む）。
- 名前の規則（`RuntimeTestNaming`）：機能と実装先は属性の名前で書き、接尾辞は `*RuntimeTests`。
  - 実装先が 1 つ：機能の名前・実装先の名前の順に並べる（例 `SaveHookInMemoryRuntimeTests`・`TranslatorParityEfCoreSqlServerRuntimeTests`）。リモートは実装先の名前の代わりに Remote とサーバーの実装先の名前を並べ、リポジトリなしは Remote だけにする。
  - 同じ機能 × 実装先を担当するクラスが 2 本以上あるときは、実装先の名前と接尾辞の間に区別の語を挟む（例 `SaveHookAdoSqliteBinaryWriteRuntimeTests`・`RemoteTransportRemoteServerEngineRuntimeTests`）。区別の語は大文字で始め、実装先の名前（`RuntimeTarget` の値の名前）で始めない（リポジトリなしのクラスがサーバーを名乗る名前や、別の実装先を担当する名前に読めないようにする）。区別の語は名前がぶつかるときだけ使い、組の主（ほかの実装先に同じ基底の兄弟があるクラス）は区別なしにする。
  - 実装先が 2 つ以上かエンジン：機能の名前で始める（例 `BackendParitySqlServerRuntimeTests`・`MultiTargetRepositoryRuntimeTests`）。間は自由。
  - 規則に合わない既存のクラスは既知の一覧 `RuntimeTestNamingKnown`（理由つき）に載せ、`GuardKnownList` で 2 方向に照合する（一覧に無い違反も、無くなった・合うようになったクラスも赤）。今の一覧は双方向同期のクラス 14 本だけで、どの行も理由は「名乗る機能と実装先の名前へ、同期のテストの構成と一緒に付け直すまで残す」。改名したら一覧から消す。基底クラス（`*RuntimeTestsBase`）は抽象で走査の外なので規則を掛けない。ガード：`RuntimeTestMatrixTests.NewRuntimeTestClasses_FollowNamingRule`。
- 運用：
  - テストのクラスを足すときは属性を書き、そのセルの空きの宣言を消して生成物を書き直す。空きの宣言を残したまま属性を付けると、その列は空きと担当の両方で赤になり、`RuntimeMatrixRows` の宣言を消すと緑になる（続けて生成物を書き直す）。
  - ガード：`RuntimeTestMatrixTests`（`Targets_MatchProductDialects`・`EveryRuntimeTestClass_ShouldAppearInMatrix`・`EveryMatrixCell_ShouldBeCoveredOrDeclaredAsGap`・`Matrix_ShouldBeMostlyCovered`・`RuntimeMatrixDrift_MatchesRecord`・`NewRuntimeTestClasses_FollowNamingRule`・`Checks_NameEveryProblemShape`）。

## 列の型 × 列の役割を動かす段

QuickER.Tests の生成の段（`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CLAUDE.md`「列の型 × 列の役割（ColumnRoles）」）がコンパイルした組を、保存先で動かす。行列の機能は `ColumnTypeRole`。

- 組と図は `ColumnRoleGrid` から引く（Compile のリンク）。実装先への割り当ては `ColumnTypeRoleCells`。PostgreSQL は、その型の PostgreSQL の綴りの組があればそれを使う。
- 操作は `ColumnTypeRoleScenario` の手順（保存・取得・並べ替え・一意と参照の事前チェック・複製・転送の往復・EditModel・Stream・NULL の行・削除。インメモリは、`object` で受けるキーを別の数の型で渡す読み取り `find-by-object` も）。1 つの手順が失敗しても残りの手順を流し、手順ごとに 1 つの失敗として数える。
- 値は `ColumnTypeRoleValues` に、型の水準ごとに互いに違う値を書く。値の端は値の束縛の生成の表と実装先どうしの一致が受けるので、ここには普通の値を置く。
- 実装先を足すとき：基底 `ColumnTypeRoleRuntimeTestsBase` の派生を 1 つ書き（保存先の作り方と `ColumnTypeRoleStoreTraits`）、属性を付け、`RuntimeMatrixRows` の空きを消す。
- 流さない組は `ColumnTypeRoleNotGenerated` に、実装先ごとのセルと理由を書く。割り当てが外す組と 2 方向に照合する。
- DB が値を作る列（採番・計算）の組は、製品の DDL の対象の列の 1 行だけを、採番か式の定義へ書き換えて流す（`ColumnTypeRoleSchema`）。図は式と採番の定義を持たないため。書き換える実装先も宣言と照合する。採番の役割の綴り（`ColumnTypeSpelling` の `Identity`）が PostgreSQL の `serial` の仲間の組だけは、型の綴りだけで DB が採番するので、製品の DDL のまま流す。
- 既知の失敗は `ColumnTypeRoleKnownFailures` に、原因ごとに実装先・手順・組の条件・失敗の文の断片を書く。外し方は生成の段と同じ（`tests/QuickER.Tests/CodeGen.CSharp/CodegenConfig/CLAUDE.md`「2 つの総当たりの共通の決まり」）。
- 夜間は値オブジェクトありと除外なしの構成を足す（`QUICKER_COLUMN_TYPE_ROLE_NIGHTLY_CELLS`）。足すのは SQLite とインメモリだけで、PostgreSQL は普段の組だけを流す。
- ガード：`ColumnTypeRoleGridTests`（網羅・外す組・書き換える DDL・宣言の空振り・値の表）・`ColumnTypeRoleInMemoryRuntimeTests`・`ColumnTypeRoleAdoSqliteRuntimeTests`・`ColumnTypeRoleEfCorePostgreSqlRuntimeTests`・`GeneratedRuntime/ColumnTypeRole`。
