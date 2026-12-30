# QuickER.Runtime の詳細：値オブジェクト

索引は `src/QuickER.Runtime/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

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
- `ValueObjectDecimalRules` は、小数の桁（scale）が全体の桁（precision）より多い列（`numeric(2,4)`）も、絶対値が 10 の（precision − scale）乗より小さいかで見る。整数部の桁数で見ると桁数が負になり、0 も含めて全部の値を断る。OpenAPI の説明書の範囲とインメモリの見本の値も、同じ範囲に収める。ガード：`DecimalRangeTests`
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
