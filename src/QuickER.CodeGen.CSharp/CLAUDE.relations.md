# QuickER.CodeGen.CSharp の詳細：同期・グラフ保存・参照チェックの対象

索引は `src/QuickER.CodeGen.CSharp/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

## 同期の対象の判定

同期の支援の生成で、どの表が同期するかは `CSharpGenerationModelBuilder.IsSyncEligibleTable` の 1 つ（主キーが 1 列・名前がスキーマ修飾でない・同期の対象にしない印〔`Entity.ExcludeFromSync`〕が無い）が決める。

- 記述子を作る絞り込み（`BuildSyncTables`）と、同期できる表が 1 つも無い図を断る検査（`CSharpCodeGenerationService.ValidateSyncSupport`）が両方これを通す。片方へだけ条件を足すと、記述子を作らない表を数えて検査が通り、同期の無い生成物ができる（またはその逆）。
- 印の表は記述子を持たないが、参照元の計数（`LocalReferences`・`UnlistedReferencingTableNames`）には数える（main の DB にあり、洗い替えの範囲の外からの参照の判定に要る）。計数はこの判定を通さない。スキーマ修飾の表は数えない。
- 診断：印の表は Info `CodeGen_Info_SyncFlaggedTables` で名指しし、スキーマ修飾の Warning には数えない（印の付いたスキーマ修飾の表も Info だけ）。同期する表が DB の持つ外部キー（論理でない）で印の表を参照する組は Warning `CodeGen_Warning_SyncReferencesFlaggedParent` で「子 → 親」を全部名指しする。同期を生成しない構成ではどちらも出さない。
- 生成物：印の表のエンティティはクラスの `[ExcludedFromSync]` を持つ（同期の生成と `IncludeDataAnnotations` に依らず付ける。C# リバースはこの属性だけを読む）。同期を生成するとき、登録は印の表のローカルの名前（`DiagramExcludedTableNames`。スキーマ修飾の表は除く＝`CSharpSyncFlaggedTableModel.DropsLocalTracking`）と型（`DiagramExcludedEntityTypes`）の一覧を持ち、ガードと登録の断りへ渡す（実行時は `src/QuickER.Runtime.Sync/CLAUDE.md`「図で同期の対象にしない表の片付け」）。
- 壊すと：印の表に記述子とトリガーができてどの構成でも同期されるか、印の表から同期する表への参照が洗い替えの判定から漏れて、範囲の外の行を巻き添えで消す。
- ガード：`CodegenCaseTests` の行 `diag-sync-flagged-table-excluded-info`（参照元に数える exec を含む）・`diag-sync-only-flagged-tables-is-error`・`diag-sync-table-referencing-flagged-parent-warns`・`diag-sync-table-referencing-flagged-parent-names-every-child`・`diag-sync-flagged-schema-qualified-table-no-schema-warning`・`diag-sync-flagged-schema-qualified-table-info`・`diag-sync-flagged-without-sync-support-no-diagnostic`・`code-flagged-table-attribute-regardless-of-data-annotations`・`FormatRoundTripTests`（規則の行 `csharp-rule-sync-exclusion-*`＝C# リバースの読み方）。

## 同期の主キーの型

同期は、行を両方の DB で突き合わせるのに主キーのテキスト形を使う。テキスト形を持つ C# の型は `CSharpGenerationModelBuilder.HasSyncKeyText` の一覧だけで、`BuildFormatKey` と `BuildParseKey` はその型だけを書く。

- 持たない型（PostgreSQL の配列・`IPAddress`・`IPNetwork`）を主キーにした表があれば、生成時エラー `CodeGen_Error_SyncUnsupportedPrimaryKeyType` で表・列・型を名指しする。同期の 2 つの DB（SQL Server と SQLite）のどちらにも無い型で、値を突き合わせる書き方を決められない。同期しない表は、図の同期の対象にしない印で外せる。
- 判定は同期する表（`IsSyncEligibleTable`）の主キーだけに掛ける。主キーでない列は、その型でも断らない。
- 型の違う列を結ぶ論理の外部キーで、子の列だけがテキスト形を持たないときは、断らずにその参照を親参照（`ParentReferences`）へ出さない（親のキーと同じ文字列にならない）。
- `bool` は、書式を取る `Parse` を明示的な実装でしか持たないので、`bool.Parse(keyText)` と書く。
- 壊すと：一覧に無い型を既定の腕へ流すと、診断がエラー 0 のまま生成物がコンパイルできない。型マッパーが新しい型を返すようになったら、往復を確かめてから一覧へ足す。
- ガード：`CodegenConfig/ColumnRoles`（構成 `Sync`・`SyncValueObjects`。主キーになる役割の全部で、型マッパーが返す型の全部の往復か断りを照らす）・`CodegenCaseTests` の行 `probe-sync-key-text-parent-reference-without-key-text`。

## グラフ保存が辿る子と論理の制約の印

- **グラフ保存が辿る子か**は、生成器の `NavigationInfo.IsGraphSaveChild` の 1 か所だけが決める（子方向で、リレーションに `ExcludeFromGraphSave` の印が無い。親参照はいつも偽）。読み手は 4 つで、`!IsParentReference` を写して読まない。
  - 属性の `Cascade`
  - EditModel と Mapper に載せるか（`EditModelNavigations`）
  - `IncludeGraph()` の閉包の辺
  - OpenAPI の `EntityShape.Children`（保存の応答の列の値）
- 印のある子方向は `[NavigationReference]` の `cascade` と `isParentReference` がどちらも false になる。グラフ保存・カスケード削除・`MarkAdded(includeChildren: true)`・`IncludeGraph()` は辿らず、Include（`IsParentReference` と `IsCollection` だけを読む）だけが子として読む。
- その親の側の **グラフ保存で自分を所有する親か**は、`NavigationInfo.IsGraphSaveParent` の 1 か所が決める（親参照で、リレーションに同じ印が無い。子方向はいつも偽）。読み手は型付き `ParentModel` の判定（`ResolveTypedParentModelTypeName`）で、`IsParentReference` を数えない。
  - 印のあるリレーションの子方向は EditModel に載らないので、その親は子の基底の `ParentModel` を一度も設定しない。数えると、所有する親 1 つと印のあるマスタ参照を持つ子に型付き版が出ず（候補が 2 つ）、印のある親だけを持つ子に決して設定されない親の型の版が出る。
  - ガード：`CodegenCaseTests` の行 `code-editmodel-typed-parent-model-for-unambiguous-parents`（invoice ← invoice_line → tax_code〔印つき〕で型付き版が出て、実行で所有する親を指す）・`code-navigation-excluded-from-graph-save`（印のある 1 対多・1 対 1 の子に型付き版が出ず、印の無い子には出る）。mutation 実証済み（判定を `IsParentReference` へ戻す・印を無視する）
- 写すと何が起きるか：
  - EditModel に載せると、保存しない子を編集できるように見える。親参照の腕で書いて、コンパイルもできない。
  - 閉包の辺を写すと、`IncludeGraph()` が保存しない子を読む。
- 多対多の印は効かない（ナビゲーションを作らない）。診断も出さない。
- 論理の制約は属性の名前つきの `IsLogical = true` で書く（`[NavigationReference]` の両側・`[UniqueConstraint]`）。論理でなければ書かない。生成器が論理の印を読むのは次の所だけで、EF Core の関係・`HasIndex`・事前チェックは本物と同じに扱う（実行時の `GraphSavePlan` と `GraphSaveDeletedReferences` は、DB が確かめない論理の外部キーを順番にも断りにも使わない）。
  - その属性
  - ナビゲーションの XmlDoc・API リファレンスの注記
  - 同期の記述子の `SyncParentReference.IsLogical`・`LogicalUniqueConstraintNames`
  - EF Core の警告 `CodeGen_Warning_EfCoreLogicalPrincipalKey`：参照先が主キーでなく、同じ 1 列の一意制約が全部論理のとき。EF Core 版だけが参照先を代替キーとして扱うため。
- C# リバース（`CSharpReverseParser`）は 2 つの印を属性から読み戻す。印として読むのは `true` / `false` のリテラルだけで、引数の足りない属性とリテラルでない式は印の無い形（グラフ保存が辿る・DB に作る）として読む。
  - グラフ保存の対象にしない印：子の側のナビゲーション（7 引数で `isParentReference` が `false`）の `cascade` が `false`。親参照の側の `cascade` はいつも `false` なので数えない。同じリレーションのどれか 1 つのナビゲーションにあれば印を付ける
  - 論理のリレーション：どちらかの側の `[NavigationReference]` の `IsLogical = true`。論理の一意制約：`[UniqueConstraint]` の `IsLogical = true`
  - マージ取込は印を運ぶ取込として取込の印を採る（`src/QuickER.Provider/CLAUDE.md`「論理の制約と差分」）
  - ガード：`FormatRoundTripTests`（形の行 `graph-save-exclusion-carried-by-excel-reported-by-dbml-mermaid`・`logical-relationship-carried-by-excel-reported-by-dbml-mermaid`・`logical-unique-carried-by-excel-reported-by-dbml-mermaid` の C# リバースの期待／規則の行 `csharp-rule-graph-save-*`・`csharp-rule-logical-*`）・`FormatMergeTests`（行 `merge-csharp-diagram-only-flags-*`）・`CodeReverseCommandServiceTests.Run_DiagramOnlyFlags_TakeFlagsFromCode`
- ガード：`CodegenCaseTests` の次の行。mutation 実証済み（判定を `!IsParentReference` に戻す・閉包の辺・EditModel の除外・Strip・インメモリの飛ばし・2 つの属性の出力・同期の 2 つの印・警告の条件）。
  - `code-navigation-excluded-from-graph-save`（1 対多と 1 対 1 の子の腕）
  - `code-logical-constraints-attribute-is-logical`
  - `code-logical-constraints-efcore-keeps-relationship-and-index`
  - `diag-efcore-logical-principal-key-warns`・`diag-efcore-logical-principal-key-with-real-unique-no-warning`・`diag-efcore-logical-principal-key-without-efcore-no-warning`
  - 関係の判定の段 `relation:many-to-many-graph-save-mark-ignored`

## 参照チェックが数える外部キー

生成 Repository の `CheckReferencesAsync`（共通面 `IRemoteRepositoryCore` に 1 回だけ宣言し、QuickER 版・EF Core・インメモリの基底が共有エンジン `ReferenceChecker` へ渡す・リモートは同じ答えを HTTP で運ぶ）が数える外部キーの集合は、`ReferenceCheckForeignKeys.Resolve` の 1 か所だけが決める。

- 数えるのは DDL が作る外部キー（`ConstraintNames.DefinesForeignKey`＝多対多でなく、列ペアが 1 組以上で、両端の列を引ける）のうち、参照先がその表のものすべて。論理の外部キーかは読まない（DB に制約が無くても、子の行が親の値を使っていれば削除の判断に要る）。列ペア 0 件・図に無い列を指すリレーションは DDL と同じく黙って数えない。
- 外部キーの形でも、4 つの実装先で同じ答えを出せないものは外し、警告で名指しする。子の表の主キーが 1 列でない（`CodeGen_Warning_ReferenceCheckChildWithoutSingleKey`＝QuickER 版のクエリの土台とインメモリのストアが主キー 1 列の行しか扱えない）と、子の列と親の列の C# の型が違う列ペアを持つ（`CodeGen_Warning_ReferenceCheckColumnTypeMismatch`＝等値の式に変換が入り、翻訳器が断るか縮める変換が別の行に当たる）。
- per-entity の記述子（数える外部キーを持つ表だけ）と警告は同じ `Resolve` の結果から作る。C# 生成の中で `ConstraintNames.DefinesForeignKey` を呼ぶのはこのクラスだけで、写しを作ると記述子と警告が数える集合と食い違う（警告していない外部キーが黙って数えられないか、警告した外部キーを数える）。
- エンジンは、親の値に NULL を含む外部キーを照会しない（記述子の `HasAllValues`。NULL を持つ子を数えると実装先ごとの NULL の意味論で答えが割れる）。自己参照は自分の行を数えない。拡張点 `CollectCustomReferenceChecks` が足した参照は、図の外部キーの参照の後ろに並ぶ。
- 名前付きクエリは `CheckReferences` と名付けられない（生成メソッド名 `CheckReferencesAsync` が `QueryDefinitionRules.ReservedMethodNames` にある）。
- EditModel からの入口（生成 EditModel の `CheckReferencesAsync` と、コレクションの拡張）は、同じ Repository の `CheckReferencesAsync` を保存先の行の値で組んだ Entity で呼ぶだけで、数える外部キーを決めない（`src/QuickER.Runtime/CLAUDE.md`「保存先の値と参照チェック・一括の一意性検証」）。
- ガード：`SourceRuleTests`（規則 `reference-check-foreign-key-set-calls`）・`CodegenCaseTests` の行 `code-reference-check-contract-and-descriptors`（数えない 2 本の警告を含む）・`code-reference-check-descriptors-public-when-layered`・`code-reference-check-inmemory-and-efcore-bases-share-engine`・`diag-reference-check-undefined-foreign-keys-not-counted-without-warning`・`diag-query-named-check-references-reserved-method-name`・`exec-reference-check-sqlite-answers`・`exec-reference-check-sqlite-custom-hook-follows-diagram-checks`・`BackendParityRuntimeTests`（シナリオ `reference-check-customer-foreign-keys`・`reference-check-composite-foreign-key`・`reference-check-self-reference-and-hook`・`key-shape-guidkey`・`key-shape-binary`・`key-shape-dotted`）・`BackendParitySqlServerRuntimeTests`（ケース `key-shape-*` のリモートの面）。mutation 実証済み（NULL の守りを外す・複合の 2 つ目の列の条件を消す・フックの参照を足さない・先頭へ置く、のそれぞれで 5 実装先とも赤）
