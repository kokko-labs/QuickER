# QuickER.Provider の詳細：計画の構造

索引は `src/QuickER.Provider/CLAUDE.md`。このファイルは自動では読まれない。本文の「見出し」だけの名指しは、索引の同じ見出しから辿る。

### 2 段構造と方言の宣言

- スキーマ同期は「`SchemaDiffService.Compute`（差分検出・方言中立）→ `SyncPlanner.BuildPlan`（選択済み差分から方言中立の `SyncPlan`）→ `ISyncScriptBuilder.Build`（方言別の SQL）」の 2 段。
- `SyncPlanner.BuildPlan`（と、断られる変更の説明 `SyncPlanner.ExplainRefusedChanges`）は、計画器（`Sync/StepPlanner.cs` の `StepPlanner.Plan`）が作った文の並びの計画（`SyncPlan`）をそのまま返す（「逐次 DDL の組み立て」「計画の文と由来と対」）。方言ビルダーと入口の検証は、その文を読む（「文を読む方言ビルダー」）。
- 文で表せない項目（差分が必ず持たせるメンバーの無い項目）を渡すと、`BuildPlan` は項目の種類と無いメンバーを名指しした `InvalidOperationException` で断る（差分〔`SchemaDiffService.Compute`〕が作る項目はどれも文で表せる）。
  - 壊すと：項目が黙って計画から落ちるか、方言ビルダーの奥で別の例外になる。
  - ガード：期待の行 `plan-item-without-required-member-is-refused`・能力の組の網の関係 N4（製品が文で表せない計画を理由つきで断る＝違反の頭 `relation N4: product plan:`。`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「能力の組の網」）。
- 方言差は `SyncDialectCapabilities` でプランナーと差分へ宣言する。全プロパティは `required` で既定値を持たない（足した能力を書き忘れた方言が旧来の値で黙って動かないため）。
  - 主なもの：`SupportsAlterColumn`・`SupportsForeignKeyAlter`・`SupportsDescriptions`・`PersistsForeignKeyConstraintNames`・`ColumnReorder`・`AlterColumnRequiresForeignKeyRebuild`・`AlterColumnRequiresKeyConstraintRebuild`・`ForeignKeyRequiresLeadingIndex`・`TransactionalDdl`・`ReferencedKeyRequiresSameColumnOrder`・`SetDefaultRequiresColumnDefault`・`SupportsComputedColumnTypeChange`・`SupportsUniqueConstraintOnPrimaryKey`・`SupportsOnUpdateAction`・`SupportsSetDefaultAction`・`ChecksDefaultOnColumnTypeChange`・`SupportsSchemaQualifiedTableNames`・`ForeignKeyAllowsStringLengthDifference`・`ForeignKeyAllowsIntegerWidthDifference`・`ForeignKeyColumnWidening`・`IncompatibleForeignKeyTypeVerdict`・`DifferingForeignKeyTypesOnAddition`・`UniqueConstraintComparesPartiallyNullKeys`・`TypeKindChangeRequiresEmptyColumn`・`PrecisionDecreaseRequiresEmptyColumn`・`FillOfAddedNotNullColumn`・`AllowsColumnWithoutType`・`WidensType`・`RevalidatesOnRowCopy`・`LengthLimits`・`AlterColumnBlockedByComputedColumn`・`ComputedColumnInPrimaryKey`・`ConstraintNameScope`・`UnqualifiedTableSchema`・`AllowsDuplicateForeignKeyDefinitions`。
  - 能力の値と扱いの表のマスの一致は `CapabilityTreatmentParityTests` が照合する。方言ごとの値の一覧は `docs/database.md`（.ja）の方言の表。
- 逐次 DDL の方言（SQL Server・PostgreSQL・MySQL・Oracle）は差分をそのままセクション化する。SQLite はテーブル再構築方式（「テーブル再構築の合成」）。
- 列順の同期は SQLite（再構築へ畳む）と MySQL（`SyncPlan.Reorders`）だけ。選択可能な `ReorderColumns` 項目（既定未選択）として出し、ほかの 3 方言（`ColumnReorder=None`）は選択不可の案内項目だけ。
  - 検出は追加・削除を除いた共通列の相対順序の比較。真ん中への列追加だけでは差分にならず、列は末尾に付いて次の同期で並びの差分が出る。
- 実行失敗後は差分を自動再計算する（部分適用の後に古い差分を表示し続けない）。

### live の状態と識別の型

置き場所は `src/QuickER.Provider/Sync/State/`（名前空間 `QuickER.Provider.Sync.State`・internal）。

- 同期の計画（`SyncPlanner.BuildPlan` から呼ぶ `Sync/` の段）は、DB の今の図（live の表・リレーション）を `LiveSchema` からだけ読む。
  - `LiveSchema.From(context)` を計画器の入口（`StepPlanner.Plan`）で 1 回だけ呼び、各段へ渡す。持つのは、取込の並びの表とリレーション（`Entities`・`Relationships`）・表を名前で引く索引（`Tables`＝差分と同じ `NameLookup`）・親子の表と列ペアまで解決できた外部キー（`ForeignKeys`＝`ForeignKeyColumnPairResolver.ResolveAll`）・その組の集合（`ForeignKeyPairs`）・外部キーの実効名（`ForeignKeyNames(limit)`＝`ConstraintNames.ResolveForeignKeyNames`。直前に求めた 1 つの上限の結果を覚える）。
  - 計画の中で文脈の `LiveEntities`・`LiveRelationships` を直接読まず、`ForeignKeyColumnPairResolver.ResolveAll` を呼び直さない。段ごとに索引・一覧を作り直すと、表の引き方・解決できない外部キーの落とし方・実効名の求め方が段ごとに割れる。
  - live の表・リレーションから決まらない入力（索引・トリガー・`CREATE TABLE` の原文・列の既定値・取込警告・ビューなどの判定器・作り直しを止める物）は `SyncPlanContext` から読む。
- 計画が表・列・制約を照合する識別は `SchemaIds.cs` の型で、各型の `Of` で作る（位置指定の record のコンストラクターは受け取った値を畳まずに持つので、畳む前の名前を直接渡さない）。名前はどれも `SchemaNames.Key` で畳んで序数で比べる。
  - `ColumnId`：表と列。成分ごとに持つので、表名と列名の境目をずらした名前どうしは等しくならない。
  - `ForeignKeyPairId`：子の列と親の列の 1 組（向きを見る）。
  - `UniqueConstraintId`：表・DB の名前・構成列。名前のある制約は列集合（列の並びは見ない）、名前の無い制約（null・空文字列として持つ）は列の並びで見分ける（「一意制約の照合キーと付け直し」）。
  - `ForeignKeyId`：子の表・親の表・列ペアの並び（宣言順）・実効名・参照アクション（「外部キーの暗黙の外し直し」）。
  - `PlanIdentity`（`Sync/State/PlanIdentity.cs`）の `ColumnKey`・`ForeignKeyPairKey`・`UniqueConstraintKey`・`ForeignKeyKey` は、項目・モデルからこれらの型を作る入口。
- ガード：`SourceRuleTests` の規則 `sync-live-schema-single-source`（`SyncPlanner.cs`・`SyncPlanContext.cs` と `Sync/` のフォルダ〔識別の型・同期後の状態・選んだ項目を外す規則・計画の文〕の、`LiveEntities`・`LiveRelationships` のメンバーの読みと `ForeignKeyColumnPairResolver.ResolveAll` の呼び出し。例外は無い。`LiveSchema.cs` は範囲から除く（文脈から読む 1 か所）。自己検査の行 `sync-live-schema-single-source-forms`・`sync-live-schema-single-source-inactive-branch`）・`rule:sync-live-schema-single-source`。識別の等値と live の状態の中身は、同期計画の期待の行・能力の組の網・総当たりが計画の結果として見る。読みの限界：live の表の一覧を別の名前の引数で受け取って索引を作り直す形は規則が拾わない。

### 同期後の状態と時点

置き場所は `src/QuickER.Provider/Sync/State/PostSyncSchema.cs`（internal）。

- 同期の計画が同期後の事実（live の図に、項目の並びを当てた結果）を求める場所は `PostSyncSchema` の 1 か所。`PostSyncSchema.From(時点, 項目の並び, liveSchema, capabilities)` で作り、材料は初めて読まれたときに求めて覚える。
  - 材料：消える表・列（`Dropped`）・足す表（`AddedTables`）・主キーの変更（`PrimaryKeyChanges`）・同期後の主キー（`PrimaryKeyOf`）・外す一意制約（`DroppedUniqueConstraints`）・同期後の一意制約（`UniqueKeys`＝構成列の並びつき、`UniqueColumnSets`＝列集合）・同期後の NULL 許容（`AllowsNull`）・型が決まる列（`TypeDecidingColumns`）・項目が外す外部キー（`DroppedForeignKeys`）・列の名前の集合が変わる表の同期後の列名（`ChangedTableColumnNames`）。
  - 受けた項目の並びは、作るときに写して持つ。作った後に元の並びへ項目を足しても中身は変わらない。項目を足した後の事実が要る段は、足した後の並びから作り直す。
  - 計画の前半（`PlanSelection.PrepareSelection`＝除外の周・作り直しの展開・同期後の状態の差の項目）が、選んだ項目の最終形（`PlanStage.Selected`）の `PostSyncSchema` を 1 つ作り、計画の事実（`AssessmentFacts.PostSync`）として組み立て・評価・前寄せと前後の名指しが共有する。作った後に選んだ項目の最終形へ項目を足さない（外し直しの文は組み立てが文として足す）。
- 計画器の「同期後」は 1 つの時点ではない。時点（`PlanStage`）は計算を変えない名札で、どの段まで項目を足した並びから求めたかを呼び出しに書く。
  - 時点は 6 つ：除外の周（`ExclusionRound`）・その作り直しを展開した並び（`ExclusionRoundExpanded`）・展開と主キーの NOT NULL 化の後（`Expanded`）・端が消える外部キーの削除を足した後（`WithVanishingForeignKeyDrops`）・構成列が消える一意制約の削除を足した後（`WithVanishingUniqueDrops`）・選んだ項目の最終形（`Selected`）。
  - 除外の周の 2 つの時点（`ExclusionRound`・`ExclusionRoundExpanded`）の状態は、周の状態（`Sync/Selection/` の `SelectionState`）が並びごとに 1 つずつ作り、選んだ項目を外す規則が共有する。規則は自分で `PostSyncSchema.From` を呼ばない（「除外の周」）。
  - 時点で答えが変わる材料は 3 つ。外す一意制約は、同期後の状態の差の項目を足す各段が自分の足す前の並びを見る。同期後の一意制約は、依存の除外だけが暗黙の一意制約の削除を足す前の並びから求める。項目が外す外部キーは、選んだ項目の最終形の並びでは、選んだ削除・作り直しの展開と端が消える外部キーの暗黙の削除を含む（組み立てと評価の規則は「同じ計画が明示に外す外部キー」の意味で読む。外し直しの外部キーは組み立てが文で足すので含まない）。
  - ほかの材料（消える表・列・足す表・主キーの変更・NULL 許容・型が決まる列）は、どの時点の並びから求めても同じ答えになる（後の段が足す項目がこれらを変えない）。
  - 時点を 1 つへそろえない。そろえると、上の 3 つの材料を読む段の答えが変わる。
- `PostSyncSchema` へ寄せていない求め方が、依存の除外（`ExcludeItemsRequiringUnselected`）のローカルに 4 つある：主キーの変更の辞書（構成列が同期後に在る変更だけ・同じ表は先の項目）・足す表の集合（`Entity` の有無を問わない）・`RequireColumns`（選んだ削除を引かない）・`RemainingLiveUniquesOn`（消える表・列を引かない）。「前提が同期後に在るか」を問う別の求め方で、正本へ寄せると計画が変わりうる。再構築の方言の表の合成（「テーブル再構築の合成」）も、`PostSyncSchema` からは項目の並び（`Items`）と消える表（`Dropped.Tables`）だけを読み、同期後の主キー・一意制約などの材料は通さずに、作り直す表ごとに live の表へ項目を当てる。
- 計画の文は、共有する状態が持つ項目の並び（`PostSyncSchema.Items`）から組む（逐次 DDL の組み立て `SequentialScheduler`・再構築の合成）。状態を作る位置を前へ動かすと、その後に足した項目が計画から消える。主キーが置き換える一意制約の削除（Oracle）がこの形で消えると、警告だけが残り主キーの付与が断られる。
- ガード：`SourceRuleTests` の規則 `sync-post-sync-schema-single-source`（Provider のプロジェクトの全体の `PostSyncSchema.From` の呼び出しを「含むメソッドかプロパティ: 時点」、ほかの静的なメソッドの直接の呼び出しを「含むメソッド: メソッド名」で集め、理由つきの一覧と照合する。一覧に無い時点から求め直すと赤。除外の周の 2 つの時点は `SelectionState` の 2 つのプロパティだけを一覧に載せるので、規則のファイルで求め直しても赤。時点を `PlanStage.X` の形で書かない呼び出しは必ず名指しする。自己検査の行 `sync-post-sync-schema-single-source-forms`・`sync-post-sync-schema-single-source-inactive-branch`）・`rule:sync-post-sync-schema-single-source`。材料の中身は、同期計画の期待の行・能力の組の網・総当たりが計画の結果として見る。共有する状態を作る位置は、同期計画の総当たりの静的な規則 W2（`SyncPlan/CapabilityNet`。主キーが置き換えると名指しした一意制約が主キーの付与より前に外されている＝`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「静的な規則」）が DB なしで見る。読みの限界：`using static`・別名の `using` で受け手の名前を変えた呼び出しは規則が拾わない。

### 計画の文と由来と対

- 計画の 1 文（DB へ流す変更 1 つ）の型は `Sync/Steps/` の `SyncStep`（閉じた階層・派生 15：表の追加と削除・列の追加と変更と削除・主キーを外すと付ける・一意制約を外すと付ける・外部キーを外すと付ける・表と列の説明・表の作り直し・列を動かす）。文は方言の SQL を組み立てるのに要る値だけを持つ。文の並びの計画は `SyncPlan`（文の並び `Steps`・先頭から前寄せした文の数 `MovedFirstCount`・警告・外した項目。`Rebuilds`・`Reorders` は文の並びから導く読み取り専用のメンバー）。文の型は public（方言ビルダーが別のアセンブリにあるため）。
  - 由来（`StepOrigin`）は 3 つ：選んだ項目から来た文（`SelectedOrigin`。作り直しを展開した削除と追加は元の作り直しの項目、主キーを外す文と付ける文は元の主キーの変更の項目を持つ）・計画器が足した文（`ImplicitOrigin`＝理由 `ImplicitStepReason` の 7 つと、足した側が組み立てた説明）・複数の項目をまとめた文（`MergedOrigin`＝表の作り直し）。
  - 対（`ReaddPair`）は、制約を外す文と付け直す文が共有する参照の印。対になるのは、外部キー・一意制約の作り直しを展開した削除と追加、外部キー・一意制約・主キーの暗黙の外し直し、主キーの変更の解除と付与。利用者が別々に選んだ削除と追加は、同じ名前でも対にしない。
  - 名前の無いこともある制約の名前（`null`）は、差分の項目と同じ意味（外すときは同期スクリプトが DB から引き、付けるときは作る）。
- 計画は文の並びとして作り（文を作るのは組み立て＝`Sync/Scheduling/` と `Sync/TableRebuilds/TableRebuildScheduler`）、方言ビルダーと入口の検証は文を読む（「文を読む方言ビルダー」）。画面が読むのは警告と `Rebuilds` だけ。
  - セクションと差分の項目で表した形（`plan.Sections`）は製品に無い。同期計画のテストが読む面で、Integration のテスト側の写し（`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/SyncPlanSections.cs`）が文の並びから導く（`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「能力の組の網」）。製品のコードは、文から差分の項目を作らない。
- 計画器は、選択の前半（`PlanSelection.PrepareSelection`）で自分で作った差分の項目に印（`SchemaDiffItem.PlanMark`＝`PlanItemMark`。internal）を付ける：計画器が足した項目の理由、作り直しを展開した項目の元の項目、外す項目と付け直す項目の対。利用者が選んだ項目と、選んだ項目の一部だけを外して残した代わりの項目は印を持たない。
  - 付けるのは、作り直しの展開と同期後の状態の差の項目を足す関数が項目を作る所だけ（`new SchemaDiffItem { … PlanMark = … }` の 8 か所＝`Sync/Selection/PlanSelection.cs` の `ExpandAlters` の 4 と、`Sync/Selection/PostSyncDifferenceItems.cs` の `InjectPrimaryKeyNotNullChanges`・`InjectVanishingUniqueConstraintDrops`・`InjectUniqueConstraintsReplacedByPrimaryKey`・`BuildImplicitForeignKeyDrop` の 1 つずつ）。印を持つ項目の複製は印をそのまま持つ。
  - 計画・同期スクリプト・警告・画面は印を読まない。読むのは、組み立てが項目を文へ写す `SelectedSteps` の 2 か所（文の由来と、展開した項目の対）だけ。
- 理由：由来と対は作った側しか知らないので、作る所で記録する（後から識別の型の集合・参照の等価・名前・後ろの項目の走査で推定すると、段ごとに推定が割れる）。方言ビルダーが文のほかの形を読むと、計画器の作った文と違う物から SQL を組む経路ができる。印を付け忘れると計画器が足した項目が利用者の選んだ項目に見え、計画・画面が印に頼ると印を持たない項目と振る舞いが割れる。
- ガード：能力の組の網の関係 N4（`SyncPlanCapabilityNetRunner.StepPlanProblems`＝由来と対の形・前寄せの印・テスト側の写しの形の自己検査ほか。`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「能力の組の網」）・期待の行 `plan-implicit-unique-rebuild-on-dropped-table-drops-only`（外すだけの暗黙の一意制約の外し直しは対を持たない）・`SourceRuleTests` の規則 `sync-plan-mark-owners`（`src/QuickER.Provider` の `PlanMark` の参照を「含むメソッド: init / read」で集め、付ける所と読む所の一覧と件数まで照合する。付ける所の下限 8・読みは `SelectedSteps` の 2 か所だけ。自己検査の行 `sync-plan-mark-owners-forms`・`sync-plan-mark-owners-inactive-branch`）・`rule:sync-plan-mark-owners`。

### SQL に書く表のスキーマ

SQL Server と PostgreSQL の同期の SQL は、修飾の無い表を既定のスキーマ（宣言 `UnqualifiedTableSchema`）付きで書く。図がスキーマの名前を持てば、宣言はその名前に差し替わる（`src/QuickER.Provider/CLAUDE.sync-diff.md`「図のスキーマの名前」）。

- 修飾の無い名前は、流す接続の利用者の既定のスキーマ（PostgreSQL は `search_path`）に先に着く。取込が修飾の無い名前で返すのは `dbo`・`public` の表だけなので、付けないと、既定のスキーマがほかにある利用者の同期が、比べた表でなく自分のスキーマの同じ名前の表を変える。作る表も自分のスキーマにでき、次の差分で図と合わない（SQL Server ではその表の削除が出る。PostgreSQL では取込がその表を返さず、同じ追加がまた出る）。
- 付けるのは `StepPlanner.WithTableSchemas` の 1 か所で、計画を返す直前に、文の `TableSchema`（外部キーの文は `ParentTableSchema` も）へ入れる。DB にある表も、この計画が作る表も同じ。修飾した名前の表（`app.Orders`）と、宣言が null の方言（MySQL・Oracle・SQLite）には付けない。計画の前の段は表名で表を照らすので、この欄を読まない。
- 文の表名（`TableName`・`ChildTable`・`ParentTable`）は図の表名のまま変えない（制約の既定名は表名から作るので、スキーマを足すと名前が変わる）。SQL に書く名前は `SyncStep.WrittenTableName` で作り、方言ビルダーは表を書く所をどれも `Table`・`TableInLiteral`（動的 SQL の文字列の中）に通す。
- DDL の生成は、図がスキーマの名前を持たなければ付けない（図の名前のまま書き、表は流す接続の利用者の既定のスキーマにできる）。同期と DDL で行き先が違うことは `docs/database.md`（.ja）に書く。
- 引き換え：`dbo`・`public` に表を作る権限の無い利用者の同期は、DB に断られて全体が巻き戻る（PostgreSQL 15 以降で作った DB は、一般の利用者に `public` へ作る権限を既定で与えない）。
- ガード：静的な規則 Q1（`tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.static-rules.md`「静的な規則」）・期待の行 `realdb-default-schema-user-*`（既定のスキーマがほかにある利用者の実 DB。`realdb-default-schema-user-new-plain-table-refused-without-create-right` は権限の無い利用者）・`DialectDdlTableTests`（行 `sync-existing-table-schema-*`）。mutation 実証済み。

### 文を読む方言ビルダー

- 方言ビルダー（基底 `SyncScriptBuilderBase` と 5 方言）と入口の検証 3 つ（`SqlTypeText`・`SqlNameText`・`SqlTableShape` の `Validate(SyncPlan)`）は、計画の文（`SyncPlan.Steps`）だけを読む。差分の項目は読まない。
- 文をセクションへまとめる所は `Sync/Steps/StepSections.cs` の `StepSections.Of(plan)` の 1 か所：文を順に見て、隣り合う文を「種類・主キーのフェーズ・前寄せか（文の位置が `SyncPlan.MovedFirstCount` より前か）」が同じ間 1 つの `StepSection` にまとめる。主キーを外す文は解除のフェーズ、付ける文は付与のフェーズ。表を作り直す文（`SyncPlan.Rebuilds`）と列を動かす文（`SyncPlan.Reorders`）はセクションに入れない。
  - 見出し（`-- ===== {種類} ({n} items) =====`・主キーは `{種類}: {フェーズ}`）は、セクションの種類とフェーズの列挙の名前と、文の数から作る。
- 基底は、セクションの文を文の型で `Append*`（引数は文の型）へ振り分ける（`AppendStep`）。Oracle は基底を継がず、自前の `AppendStep` を持つ。SQLite は `Build` を上書きし、種類でセクションを選んで再構築と織り交ぜる。
- 文の型で振り分ける所は 4 つ（`StepSections.SectionOf`・基底の `AppendStep`・Oracle の `AppendStep`・`SqlNameText.PlanNames`）。どれも、セクションに入る文の型の全部を腕に持ち、知らない型は型の名前を名指しした `InvalidOperationException` にする（黙って飛ばさない）。
  - 壊すと：文の型を足したのに振り分けへ足し忘れると、その文が SQL に出ないか、その名前が検証されない。
  - ガード：`ParityTests` の行 `sync-step-switches-cover-every-step-type`（`Sync/Steps/SyncStep.cs` の派生の宣言から、セクションに入らない 2 つ〔表の作り直し・列を動かす。理由つきで宣言〕を除いた型と、4 つの振り分けの腕の型が、多重集合で一致する。足りない型・余る型・2 回ある型を名指しする。読み取りの自己検査の行 `sync-step-switches-declarations-probe`・`sync-step-switches-entries-probe`）・`parity:sync-step-switches-cover-every-step-type`。セクションのまとめ方は、期待の行 `plan-sections-are-in-fixed-order`（主キーのフェーズ）と能力の組の網の関係 N4 の前寄せの印が見る。mutation 実証済み（基底・Oracle の腕を 1 つ落とす・鍵から主キーのフェーズを外す・鍵から前寄せを外す）。読みの限界：腕に条件（`when`）を足して実質当たらなくした形は、照合の行は拾わない（方言の DDL の表の行が拾う）。
- 付ける外部キーの名前は、文の名前（差分が求めた名前か、リレーションの名前）か、子と親の表名からの既定名（`SyncScriptBuilderHelper.ForeignKeyNameToAdd`＝`ForeignKeyStepNames.Added`。計画器の歩きと同じ求め方）。項目から求める名前（`PlanIdentity.SelectedForeignKeyName`＝選択と評価の警告）と同じ名前になる。
- 計画を手で組むテストは、共有の補助（`tests/QuickER.Tests/Provider/HandBuiltSyncPlans.cs`）で文から組む（項目から組むときは、製品の `SelectedSteps.From` で文へ写す）。

### セクションの順序

- 文の種類の順（組み立ての `StepOrder`）は DropFK → DropUnique → DropTable → AddTable → AddColumn → PK:Drop → AlterColumn → PK:Add → DropColumn → AddUnique → AddFK → SetTableDescription → SetColumnDescription。セクションは、`StepSections.Of` がこの順の文をまとめたもの（「文を読む方言ビルダー」）。
- 表の削除を表の追加より前に置く。表の名前を変える同期で新しい表が古い表の一意制約の名前を引き継ぐと、制約名がスキーマの中で一意な方言では、追加が先だと同じ名前とぶつかって失敗する。古い表の削除を選ばなければ、表の追加は名前の重なりで初めから選ばれず、選べば止まると知らせる（`src/QuickER.Provider/CLAUDE.sync-refused.md`）。
  - 削除する表を参照する外部キーは、その前の FK 解除で外れている（`InjectVanishingForeignKeyDrops`）。
  - 暗黙コミットの方言では、削除の後の作成が失敗すると古い表は消えたまま残る（docs に明記）。
- SQLite の同期スクリプトは独自の順序のまま（一意制約の名前がスキーマの中の名前を取らない）。
- 列を消す文は、同じ表の中で計算列 → 普通の列の順に並べ、計算列どうしは DB の列順の後ろから並べる（組み立ての `ColumnDropOrder.Arrange`。種類の順に並べた後に当てる）。
  - 計算列が読む列を先に消す文は DB が断る。図は式を持たず、どの列を読むかが分からないので、同じ表の計算列を全部先に消す。計算列を読む計算列を作れるのは MySQL だけで、読む列は読まれる列より後ろに並ぶ。
  - 計算列かは DB の列で決める。動かすのは列を消す文どうしだけで、ほかの文の位置と普通の列どうしの順は変えない。
  - 残る穴：計算列を消し、式が読んでいた列の型を変える同期は、列の変更の段が先なので SQL Server・PostgreSQL・Oracle が断る（行 `realdb-computed-dropped-while-source-type-changes`）。
  - 壊すと：計算列が元の列より後ろに並ぶ表で、両方を消す同期を SQLite のほかの 4 方言が断り、暗黙コミットの方言では前の文が適用されたまま残る。
  - ガード：期待の行 `realdb-computed-and-source-dropped-*`（5 方言の実 DB と網）・`SyncPlan/LossMatrix`（規則 L3）。台帳の項目 `m4-pe3`。mutation 実証済み。
- 固定は期待の行 `plan-sections-are-in-fixed-order` と実 DB の行 `realdb-rename-table-keeping-unique-name-drops-old-table-first`（5 方言）。mutation 実証済み。

### 同期の総当たりと期待の行

- 同期計画の単体テストと実 DB の同期の統合テストは、期待の行（`SyncPlanExpectationRows.*.cs`）と同期計画の総当たりへ寄せてある。行の書き方と照合の仕組みは `tests/QuickER.Tests.Integration/Dialects/SyncPlanFuzz/CLAUDE.md`「期待の行と実 DB の段」。
