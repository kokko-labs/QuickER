# QuickER.Runtime の詳細：拡張シム層とパッケージ

索引は `src/QuickER.Runtime/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## 生成コードの汎用性

- 生成される C# は CommunityToolkit 等の UI フレームワークに依存させない（WPF 以外でも使える設計）。
- Repository 生成は単一キー・アプリ側採番前提（複合キー・DB 自動採番は対象外）。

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
