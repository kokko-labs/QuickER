# 生成コードの使い方

*[English](code-generation.md) | 日本語*

QuickER が生成する C# コードの構成と、その使い方をまとめます。
読者は .NET の開発者を想定し、C# と、ADO.NET または EF Core の基礎知識を前提とします。
生成の手順は [CLI リファレンス](cli.ja.md)、動く実例は [samples/ec-order](../samples/ec-order) を参照してください。

## 目次

この文書は次のページに分かれています。
まずこのページの[生成されるもの](#生成されるもの)を読み、続けて保存、Repository とクエリ、バックエンドのページを読んでください。
残りのページは必要なところだけを読んでください。
値オブジェクトと、機能を足すオプション・出力の形を変えるオプションは、どれも既定では出力しないため、使わないオプションの節は読み飛ばせます。

**このページ**

- [生成されるもの](#生成されるもの)
- [ランタイムパッケージ参照モード（`--use-runtime-packages`）](#ランタイムパッケージ参照モード--use-runtime-packages)
- [層別フォルダ出力（`--layered-output`）](#層別フォルダ出力--layered-output)
- [生成コードのサブフォルダ（`--code-subdir`）](#生成コードのサブフォルダ--code-subdir)
- [API リファレンス（`.g.md`）](#api-リファレンスgmd)
- [生成ファイルのヘッダー](#生成ファイルのヘッダー)
- [既存コードベースとの共存](#既存コードベースとの共存)
- [ライセンス注記](#ライセンス注記)

**[保存：EditModel・グラフ保存・フック・事前チェック](code-generation-saving.ja.md)**

- [EditModel の保存ワークフロー](code-generation-saving.ja.md#editmodel-の保存ワークフロー)
- [グラフ保存（親子まとめて 1 回で保存）](code-generation-saving.ja.md#グラフ保存親子まとめて-1-回で保存)
- [Save フック（`ISaveHook`）](code-generation-saving.ja.md#save-フックisavehook)
- [重複の事前チェック（`CheckUniquenessAsync`）](code-generation-saving.ja.md#重複の事前チェックcheckuniquenessasync)
- [参照の事前チェック（`CheckReferencesAsync`）](code-generation-saving.ja.md#参照の事前チェックcheckreferencesasync)

**[Repository とクエリ](code-generation-queries.ja.md)**

- [QuickER 版 Repository](code-generation-queries.ja.md#quicker-版-repository)
- [クエリ（式木 → SQL 変換）](code-generation-queries.ja.md#クエリ式木--sql-変換)
- [グラフ取得（`IncludeGraph`）](code-generation-queries.ja.md#グラフ取得includegraph)
- [生 SQL の逃げ道](code-generation-queries.ja.md#生-sql-の逃げ道)

**[バックエンド](code-generation-backends.ja.md)**

- [EF Core モード（`GenerateEfCoreRepositories`）](code-generation-backends.ja.md#ef-core-モードgenerateefcorerepositories)
- [テスト用インメモリ Repository（`GenerateInMemoryRepositories`）](code-generation-backends.ja.md#テスト用インメモリ-repositorygenerateinmemoryrepositories)
- [マルチターゲット Repository（sqlserver + sqlite）](code-generation-backends.ja.md#マルチターゲット-repositorysqlserver--sqlite)
- [デスクトップアプリで接続先を切り替える](code-generation-backends.ja.md#デスクトップアプリで接続先を切り替える)

**[DB が値を作る列とバイナリ列](code-generation-columns.ja.md)**

- [DB が値を作る列の比較](code-generation-columns.ja.md#db-が値を作る列の比較)
- [rowversion 列と楽観排他](code-generation-columns.ja.md#rowversion-列と楽観排他)
- [計算列・生成列](code-generation-columns.ja.md#計算列生成列)
- [DB が採番する列](code-generation-columns.ja.md#db-が採番する列)
- [トリガーのある表](code-generation-columns.ja.md#トリガーのある表)
- [無制限バイナリ列の除外（`ExcludeUnboundedBinaryColumns`）](code-generation-columns.ja.md#無制限バイナリ列の除外excludeunboundedbinarycolumns)

**[値オブジェクトと拡張](code-generation-extending.ja.md)**

- [値オブジェクト（`GenerateValueObjects`）](code-generation-extending.ja.md#値オブジェクトgeneratevalueobjects)
- [partial 拡張点](code-generation-extending.ja.md#partial-拡張点)
- [生成される基底クラスの拡張](code-generation-extending.ja.md#生成される基底クラスの拡張)

**[リモート](code-generation-remote.ja.md)**

- [リモート対応インターフェイス（`--generate-remote-contracts`）](code-generation-remote.ja.md#リモート対応インターフェイス--generate-remote-contracts)
- [リモートサービス（`--generate-remote-services`）](code-generation-remote.ja.md#リモートサービス--generate-remote-services)

**[双方向同期](code-generation-sync.ja.md)**

- [双方向同期の支援（`--generate-sync-support`）](code-generation-sync.ja.md#双方向同期の支援--generate-sync-support)

## 生成されるもの

| カテゴリ | 内容 |
|---|---|
| Entity | テーブルに対応する POCO。UI フレームワーク非依存（CommunityToolkit 等に依存しない）。`RowState`（Unchanged / Added / Updated / Removed）と `MarkAdded()` などの状態遷移メソッド、ナビゲーションプロパティ（親参照・子コレクション）を持つ |
| EditModel | 画面編集用のモデルと Entity との相互変換。各列は確定値と画面入力文字列（`BindingXxx`）の 2 表現を持つ |
| Mapper | Entity ⇄ EditModel の変換器。ロードは無損失（下記） |
| 値オブジェクト（オプション） | 列名ごとの値オブジェクト型（`CustomerIdValue` など）。`GenerateValueObjects` 有効時のみ（[値オブジェクト](code-generation-extending.ja.md#値オブジェクトgeneratevalueobjects) 参照） |
| Repository 共通契約 | `IRepository<TEntity, TKey>` と各エンティティのインターフェイス（`ICustomerRepository` など）。QuickER 版 Repository と EF Core 版 Repository が同じ契約を実装する |
| QuickER 版 Repository 実装 | 方言別（SQL Server / SQLite）の軽量実装＋ DI 登録拡張 |
| EF Core 版 Repository | `QuickErDbContext`（Fluent 構成込み）＋ EF Core 版 Repository ＋ DI 登録拡張 |
| ランタイム | 上記が使う固定コード（既定でインライン出力。パッケージ参照モードあり） |

```mermaid
flowchart LR
  ui["画面"] <-->|BindingXxx| em["EditModel"]
  em <--> mp["Mapper"] <--> en["Entity"]
  en -->|取得・保存| ct["Repository 共通契約"]
  q["QuickER 版 Repository 実装"] -->|実装する| ct
  ef["EF Core 版 Repository"] -->|実装する| ct
  vo["値オブジェクト（オプション）"] -.->|列の型| en
  rt["ランタイム"] -.->|固定コード| q
  rt -.->|固定コード| ef
```

> **前提**：Repository の生成は単一主キー・アプリ側採番が対象です（複合キー・DB 自動採番のテーブルは Entity / EditModel のみ利用できます）。

> **対象フレームワーク**：生成コードは .NET 10 で開発・検証しています。
> 現状は .NET 8 でもビルドできますが、保証はしません。
> ランタイム NuGet パッケージは `net10.0` 単独のため、パッケージ参照モードは .NET 10 が必要です。

### Mapper のロードは無損失

Mapper は確定値を Entity から直接コピーし、`BindingXxx` はその確定値から導出します。
入力文字列を解析して確定値を組み立て直すことはしません。
入力文字列の精度になるのはユーザーが実際に編集した欄だけなので、読み込んだだけで表示書式が表せないもの（`DateTime` の秒未満や `DateTimeKind` など）が落ちることはありません。

バイナリ列は防御的にコピーするため、ロードした EditModel の編集がロード元の Entity へ波及しません。
`date` 列（`datetime` ではない）はカルチャの短い日付書式で表示し、末尾に "0:00:00" が付きません。

### 生成される型の名前

テーブルの型の名前はテーブル名を単数形にして接尾辞を付けたものです。
`order_items` から `OrderItemEntity`・`OrderItemEditModel`・`OrderItemMapper`・`IOrderItemColumns` と、`IOrderItemRepository` などの Repository の型ができます。
接尾辞は、名前がまだその語で終わっていないときだけ付けます。
値オブジェクトの型の名前は列名から作り（`customer_id` から `CustomerIdValue`）、同じ綴りの列は、テーブルが違っても 1 つの型を共有します。

型名がぶつかるときは、生成がエラーか警告で知らせます（[生成が断る名前](#生成が断る名前)を参照）。
判定はオプションと出力の形に依らず、生成し得るすべての名前で行うので、オプションを有効にしても、それまで生成できていた図は壊れません。
その代わり、使っている構成ではぶつからない組でも断ります。

型名は C# と同じく大文字小文字を区別して比べます。
エンドポイントの名前だけが例外なのは、ルーティングが大文字小文字を区別しないためです。

### エンティティのメンバー名

エンティティのプロパティの名前は列名をパスカルケースにしたものです。
`user_id` から `UserId` ができます。
1 つのテーブルの 2 つの列が同じプロパティ名を作るとき（`user-id`・`user_id`・`USER_ID` はどれも `UserId`）は、生成がテーブルと列を名指しするエラーで止まります。

1 つのエンティティの 2 つのメンバー名が大文字小文字だけ違うときも止まります。
比べるメンバーは列のプロパティ・ナビゲーションプロパティと、どのエンティティも受け継ぐ `RowState` です。
ほかに受け継ぐメンバー（`IsAdded`・`IsUpdated`・`IsRemoved`・`HasChanges`・`DisplayName`）は計算で出すだけで JSON に書かないので、列 `isadded` のような列とはぶつかりません。
たとえば、1 つのテーブルの列 `user_id` と `userid` は `UserId` と `Userid` を作り、列 `rowstate` は `RowState` と並ぶ `Rowstate` を、列 `orderlines` は子テーブル `order_lines` へのナビゲーション `OrderLines` と並ぶ `Orderlines` を作ります。
このコードはコンパイルできますが、エンティティを読み書きする JSON（リモートサービスと SQL Server の `Include` の読み込み）がプロパティ名の大文字小文字を区別しないので、実行時に失敗します。
判定はオプションに依らないので、リモートサービスを有効にしても、それまで生成できていた図は壊れません。
EditModel は JSON で読み書きしないので、メンバー名は大文字小文字を区別して比べます。

### ナビゲーションプロパティの名前

ナビゲーションプロパティは相手側のテーブル名から名付けます。
論理のリレーションも、実際のリレーションと同じようにナビゲーションを持ちます（[論理の制約](#論理の制約)を参照）。
親側は子テーブルの複数形（`Orders`。1 対 1 なら単数形）、子側は親テーブルの単数形（`Customer`）です。

同じ親テーブルと子テーブルの間に 2 本以上のリレーションがあるときは、その間の全リレーションを外部キー列から名付けます。
テーブル名だけで名付けると、同じ名前のメンバーが 2 つできるためです。
役割名は外部キー列の PascalCase から末尾の `Id` を除いたものです（`ship_customer_id` なら `ShipCustomer`）。
末尾が `Id` でない列と、`id` そのものの列は、親テーブルの単数形を後ろに付けます（`shipper` なら `ShipperCustomer`）。
子側は役割名です（`order.ShipCustomer`）。
親側は `{子の複数形}By{役割名}`（`customer.OrdersByShipCustomer`）で、1 対 1 なら `{子の単数形}By{役割名}` です。
このため、2 つのテーブルの間へ 2 本目のリレーションを足すと、1 本目のナビゲーションの名前も変わります。

自分自身を参照するテーブルでは、1 つのクラスが両方のナビゲーションを持ちます。
子の名前は上の規則のとおりで、テーブルの複数形（`category.Categories`）か、2 本で参照するなら `NodesByParent` と `NodesByOrigin` のような形です。
親参照の名前は、リレーションが 1 本でも、いつも外部キー列の役割名です（`parent_id` なら `category.Parent`）。
同じ名前のメンバーがクラスにもうあるときは、テーブルの単数形を後ろに付けます（`ParentCategory`）。
生成する基底クラスから受け継ぐメンバーも数えるので、`owner_id` は `Owner` でなく `OwnerCategory` になります。
どちらの名前も使われていると、生成は外部キー列を名指しするエラーで止まります。
その列か、ぶつかる相手の列の名前を変えてください。

2 つのテーブルの間の両方向のリレーションは、テーブル名から作る名前が 1 つのクラスでぶつからない限り、その名前のままです。
たとえば、`customers` から `profiles` への 1 対 1 と、`profiles` から `customers` への 1 対 1 は、どちらも `customers` にメンバー `Profile` を作ります。
このときだけ、2 つのテーブルの間の全リレーションを、向きを問わず外部キー列から名付けます（`customer.Profile` と `customer.ProfileByCustomer`）。
逆向きの 1 対多どうしはぶつからないので、名前は変わりません（`customer.Profiles` と `customer.Profile`）。

同じ子の列を同じ親の列へ結ぶ外部キーが 2 本あるときは、同じ外部キーを 2 回定義したもので、役割名でも区別できません。
生成は両方の制約名を名指しするエラーで止まります。
片方を削除してください。

ナビゲーションプロパティの XML ドキュメントコメントは、相手側のテーブルの説明（説明が無ければ `The {テーブル名} table`）と、括弧の中のナビゲーションの種類を載せます。
同じテーブルへのナビゲーションを 2 つ以上持つテーブルでは、括弧の中に外部キーの列も添えます（`The users table (reference to the parent side, linked by the entry_user_id column)` など）。

### 生成が断る名前

次の名前は、DDL には書き出せますが、C# コードの生成がエラーで止まります。
エラーはテーブルと列を名指しするので、名前を変えて生成し直してください。
図の編集と AI のツールは、これらの名前を入力した時点で断り、「断るとき」の条件も見ません（[図が受け付けない名前](er-editor.ja.md#図が受け付けない名前)を参照）。
生成で止まるのは、取り込んだ名前と保存済みの図の名前、リレーションの操作でぶつかった名前です。

次の表の名前は、それだけで断ります。
C# で同じ名前になる別の綴り（`RawSql`）と、テーブル名の複数形（`raw_sqls`）も同じです。

<!-- refused-names: single -->
| 対象 | 名前 | 断るとき | 理由 |
|---|---|---|---|
| テーブル | `entity` | いつも | 接尾辞の `Entity` を外すと何も残らず、Repository の名前を作れない |
| テーブル | `raw_sql`、`raw_sql_mapper` | いつも | Mapper が、ランタイムの型 `RawSqlMapper` と同じ名前になる |
| テーブル | `all`、`finalize`、`get_hash_code`、`get_type`、`memberwise_clone`、`to_string` | 双方向同期を生成するとき | 同期するテーブルの一覧のクラスで、もうあるメンバーと同じ名前になる |
| 列 | `row_state` | いつも | 行の状態と同じ名前になり、保存が列の値を状態として読む |
| 列 | `rowstate` | いつも | 行の状態 `RowState` と大文字小文字だけ違う名前になり、JSON で行を読み書きするときに失敗する |
| 列 | `begin_edit_core`、`collect_view_only_columns`、`edit_model_columns`、`end_edit_core`、`on_begin_edit`、`on_cancel_edit`、`on_cancel_edit_core`、`on_end_edit`、`on_validate`、`validate_self` | いつも | どの EditModel も宣言するメンバーと同じ名前になる |
| 列 | `get_next`、`get_previous`、`move_core`、`parent_collection` | いつも | EditModel が一覧の中の位置を扱うメンバーを隠し、呼べなくする |
| 列 | `sql_parameter` | いつも | 値オブジェクトが、ランタイムの型 `SqlParameterValue` と同じ名前になる |
| 列 | `check_references_async`、`validate_uniqueness_async` | Repository を生成するとき | EditModel が宣言する事前チェックと同じ名前になる |
| 列 | `uniqueness_constraints` | テーブルに一意制約があるとき | EditModel が宣言する制約の一覧と同じ名前になる |
| 列 | `register_children` | テーブルに子テーブルがあるとき | EditModel が宣言する、子を登録するメンバーと同じ名前になる |
| 列 | `parent_model` | 親テーブルが 1 つだけのとき | EditModel が宣言する、親を指すメンバーと同じ名前になる |
| 列 | `default_display_name` | テーブルに説明があるとき | エンティティが宣言する表示名と同じ名前になる |

列の行の名前は、リレーションの相手のテーブルに付けても、同じ名前のナビゲーションプロパティができるなら断ります。
たとえば、テーブル `row_state` に子テーブルを付けると、子のクラスのプロパティ `RowState` がぶつかります。

次の表は、1 つずつなら使えて、組み合わせると、作られる名前が同じか、大文字小文字だけ違うものになる形です。
例のかっこは、片方が置かれている場所です。

<!-- refused-names: combinations -->
| 組み合わせ | 例 | 重なる名前 | 生成 |
|---|---|---|---|
| 単数形が同じ 2 つのテーブル | `product` と `products` | `ProductEntity` | 止まる |
| テーブルと、ほかのテーブルの EditModel | `order` と `order_edit_model` | `OrderEditModel` | 止まる |
| テーブルと、ほかのテーブルの Repository 契約 | `order` と `i_order` | `IOrderRepository` | 止まる |
| テーブルと、ほかのテーブルのエンティティ | `order` と `order_entity` | `OrderEntity` | 止まる |
| テーブルと、ほかのテーブルの Mapper | `order` と `order_mapper` | `OrderMapper` | 止まる |
| テーブルと、ほかのテーブルのリモートの契約 | `order` と `order_remote` | `IOrderRemoteRepository` | 止まる |
| テーブルと、ほかのテーブルのリモートのクライアント | `order` と `http_order_remote` | `HttpOrderRemoteRepository` | 止まる |
| テーブルと、ほかのテーブルのインメモリの Repository | `order` と `in_memory_order` | `InMemoryOrderRepository` | 止まる |
| テーブルと、ほかのテーブルの EF Core の Repository | `order` と `ef_core_order` | `EfCoreOrderRepository` | 止まる |
| 作られる名前が大文字小文字だけ違う 2 つのテーブル | `order_item` と `orderitem` | `OrderItem` と `Orderitem` | 止まる |
| 作られる名前が同じになる、1 つのテーブルの 2 つの列 | `user_id` と `user-id` | `UserId` | 止まる |
| 作られる名前が大文字小文字だけ違う、1 つのテーブルの 2 つの列 | `user_id` と `userid` | `UserId` と `Userid` | 止まる |
| 列と、ほかの列の画面入力用のプロパティ | `name` と `binding_name` | `BindingName` | 止まる |
| 列と、ほかの列の変更のフック | `name` と `on_name_changed` | `OnNameChanged` | 止まる |
| 列と、そのテーブルのクラス | `orders`（テーブル）と `order_entity` | `OrderEntity` | 止まる |
| 列と、ナビゲーションプロパティ | `customers`（親テーブル）と `customer` | `Customer` | 止まる |
| 作られる名前が大文字小文字だけ違う、列とナビゲーションプロパティ | `order_types`（親テーブル）と `ordertype` | `OrderType` と `Ordertype` | 止まる |
| 文字も数字も含まない 2 つのテーブル名 | `---` と `***` | `GeneratedEntity` | 止まる |
| 作られる名前が大文字小文字だけ違う、別々のテーブルの列 | `user_id` と `userid` | `UserIdValue` と `UseridValue` | 警告で知らせる |

警告で知らせる組は、生成したコードがそのまま動きます。
入力した時点でも断りません。
綴りをそろえると、警告は出なくなります。

列 `display_name` と `get_display_name` では止まりません。
表示名の仕組みをそのクラスから省き、警告で知らせます。
この 2 つも、入力した時点では断りません。

テーブル・列・名前付きクエリの結果型から作る型の名前が、出力する名前空間の名前とぶつかるときも、生成は止まります。
名前空間が 2 つ以上に分かれる出力でだけ起こります。
たとえば、`RepositoryNamespace` が `App.Data`、`EntityNamespace` が `App.Data.Models` のとき、結果型を `Models` と名付けると、型と名前空間が同じ `App.Data.Models` になります。
エラーは型と名前空間を名指しするので、どちらかの名前を変えてください。
出力の設定で変わるので、入力した時点では断りません。

DBMS の側にも、名前の長さと文字の決まりがあります（[識別子の長さの上限](database.ja.md#識別子の長さの上限)を参照）。
`quicker_sync_` で始まるテーブル名は QuickER が使うので、図の編集と AI のツールは受け付けません（[取込が見ている範囲](database.ja.md#取込が見ている範囲)を参照）。

### 論理の制約

図で論理にしたリレーションと一意制約（[論理の制約](database.ja.md#論理の制約)を参照）は、実際の制約と同じように生成します。ナビゲーション・`Include`・グラフ保存も同じです。
違いは、DB がその制約を持たないことです。

- 属性が印を持ちます。論理のリレーションの両側のナビゲーションには `[NavigationReference(..., IsLogical = true)]`、論理の一意制約には `[UniqueConstraint(..., IsLogical = true)]` が付きます。
  C# リバースはこの印を読み戻します（[取込とエクスポート](import-export.ja.md#c-コードcs)を参照）。
- 論理の一意制約を確かめるのはアプリだけです。
  `CheckUniquenessAsync`・EditModel のコレクション内の重複チェック・`ValidateUniquenessAsync` は数えますが、DB は重複を受け付けます。
  インメモリのストアも、DB と同じく重複を受け付けます。
- `CheckReferencesAsync` は論理の外部キーも数えます。子の行は、DB に制約が無くても行の値を使っているためです（[参照の事前チェック](code-generation-saving.ja.md#参照の事前チェックcheckreferencesasync)を参照）。
- 同期の実行は、断られた書き込みを論理の制約では説明しません（[競合](code-generation-sync.ja.md#競合)を参照）。

> **既知の割り切り**：生成する `QuickErDbContext` は、論理のリレーション（`HasForeignKey` つきの `HasOne` / `HasMany`）と論理の一意制約（`HasIndex(...).IsUnique()`）を実際の制約と同じように構成します。ナビゲーション・`Include`・保存の順にそれが要るためです。
> EF Core は外部キーの無いリレーションを持てないので、QuickER が使わない `EnsureCreated` とマイグレーションは、両方の制約を DB に作ります。
> そのとき作る論理の外部キーは、図の参照アクションに依らず `NO ACTION` です。
> 論理の一意制約だけが一意にする列を外部キーが参照すると、EF Core はその列を代替キーとして扱います。同じ値の行を 2 つ追跡すると失敗しますが、QuickER 版とインメモリの Repository は受け付けます。
> 生成は、そのような外部キーを警告で名指しします。

### DB 型と C# 型の対応

一部の DB 型は型の名前からは分からない C# 型へ写ります。

<!-- dialect-table: csharp-types -->

| DBMS | DB の型 | C# の型 | EditModel・値オブジェクト |
|---|---|---|---|
| SQL Server | `real`・`float(1)`〜`float(24)` | `float` | 通常どおり |
| SQL Server | `float`・`float(25)`・`float(53)` | `double` | 通常どおり |
| PostgreSQL | `integer[]` などの配列 | `int[]`（要素型の配列） | 外す |
| PostgreSQL | `interval` | `TimeSpan` | 通常どおり |
| PostgreSQL | `cidr` | `System.Net.IPNetwork` | 通常どおり |
| PostgreSQL | `inet` | `System.Net.IPAddress` | 外す |
| PostgreSQL | `time with time zone`・`timetz` | `DateTimeOffset` | 通常どおり |
| MySQL | `tinyint` | `sbyte` | 通常どおり |
| MySQL | `tinyint unsigned` / `smallint unsigned` / `mediumint unsigned` / `int unsigned` / `bigint unsigned` | `byte` / `ushort` / `uint` / `uint` / `ulong` | 通常どおり |
| MySQL | `tinyint(1)`・`bit(1)`・`boolean` | `bool` | 通常どおり |
| MySQL | `bit(8)` など、1 より大きい幅 | `ulong` | 通常どおり |
| MySQL | `year` | `int` | 通常どおり |
| MySQL | `timestamp` | `DateTime` | 通常どおり |
| MySQL | `char(36)` | `Guid` | 通常どおり |
| Oracle | `NUMBER(1)` / `NUMBER(3)` / `NUMBER(5)` / `NUMBER(10)` / `NUMBER(19)` | `bool` / `byte` / `short` / `int` / `long` | 通常どおり |
| Oracle | `INTEGER`・`SMALLINT`・`NUMBER(*,0)` | `decimal` | 通常どおり |
| Oracle | `TIMESTAMP WITH LOCAL TIME ZONE` | `DateTime` | 通常どおり |
| SQLite | `REAL`・`FLOAT`・`DOUBLE` | `double` | 通常どおり |
| 共通 | `geometry`・`hierarchyid`・`sql_variant` | `string` | 通常どおり |

最後の行は代替で、型カタログが解析できない DB 型は、生成を止めないために `string` へ倒します。
生成コードからはそれと分からないので、代替で決まった列は生成時の Info 診断が「テーブル.列（元の型表記）」で名指しします。
意図した型でなければ、図の側で型を書き換えてください。

MySQL の符号なし整数を符号なしの C# 型へ写すのは、ドライバと EF Core プロバイダーが返す CLR 型に合わせるためで、符号付きの範囲を超える値も読み出せます。
真偽値の慣習（`tinyint(1)`＝`bool`）は符号付きの列だけに効きます。
`zerofill` の列は、`unsigned` を書かなくても MySQL が符号なしにするので、符号なしの C# 型へ写します（`int zerofill` は `uint`、`tinyint(1) zerofill` は `byte`）。

PostgreSQL の `serial`・`bigserial`・`smallserial` は `int`・`long`・`short` へ、MySQL の `serial` は `ulong` へ写します。
生成コードはこの列にも値を書き込むので、値はアプリが決めてください（[DB が採番する列](code-generation-columns.ja.md#db-が採番する列)を参照）。

MySQL の `timestamp` は、MySQL のドライバがどちらも返す型の `DateTime` へ写します。
MySQL は値に時差を持たず、値はセッションの時間帯の時刻です。
`char(36)` は `Guid` へ写します（QuickER が MySQL へ `Guid` の列を書き出す表記で、ドライバはどちらも既定でこの列を `Guid` として返すため）。
**UUID でない値を持つ `char(36)` の列は読めません**。
MySqlConnector はその値を断り、MySql.Data は文字列で返すので、`Guid` のプロパティでは受けられません。
そうした列は図の型を `varchar(36)` などへ変えてください。
`Guid` は小文字の 36 文字で書くので、列の大文字の UUID は行を保存すると小文字になります。

PostgreSQL の配列列は **EditModel と値オブジェクトには載りません**。
EditModel は 1 列＝1 テキスト入力の投影で配列を表す記法が無く、値オブジェクトにすると等値が参照比較になって同じ内容の配列が等しくならないためです。
**配列の要素の長さも生成コードには載りません**（`varchar(20)[]` の 20 は要素の長さですが、`[MaxLength]` は配列では要素数の意味になるため、誤った検証を宣言しません）。
該当する列は生成時の Info 診断で名指しします。
**配列列を含む UNIQUE 制約は EditModel の重複検証の対象から外れます**（検証は構成列を EditModel のプロパティとして読むため、載っていない列は読めません）。
Repository の保存前チェックはこの制約にも効き、制約そのものもデータベースに存在します。
外した制約も生成時の Info 診断で名指しします。
エンティティのプロパティ・EF Core・インメモリ Repository・リモート転送では通常どおり扱えます。

**配列の列に 2 次元以上の値がある行は読めません**（Npgsql が `InvalidCastException` を投げます）。
C# の型は 1 次元の配列ですが、PostgreSQL は宣言した次元の数を守らせないので、`integer[]` の列にも 2 次元の値が入ります。
要素が C# の値型（`int`・`DateTime` など）の配列は、NULL の要素を含む値の行も読めません。
要素が文字列・バイト列の配列（`text[]`・`bytea[]` など）は、NULL の要素を読み書きできます。
配列の列は生成時の Info 診断が、2 次元以上と宣言した列（`integer[][]`・`integer[3][3]`）は警告が名指しします。
2 次元以上のデータは `jsonb` の列に保存してください。

SQLite の REAL アフィニティ（`REAL`・`FLOAT`・`DOUBLE` など、SQLite がそう扱う型の名前）は 8 バイトの倍精度で値を持つため、単精度の `float` では読み書きのたびに値の下位の桁が落ちます。

SQLite の `decimal` の列は精度とスケールを保つ `decimal` へ写りますが、SQLite は値を NUMERIC アフィニティで持ちます。
有効桁がおよそ 15 桁を超える値は丸めて保存され、`decimal` の範囲の端に近い値は保存すると読み戻せません（[SQLite の decimal の列](database.ja.md#sqlite-の-decimal-の列)を参照）。

PostgreSQL の `interval`・`cidr`・`inet` の C# 型はドライバ（Npgsql）が返す型です。
いずれも文字列としては読めません。
**`interval` の列に年か月の成分のある値（`'1 mon'`・`'1 year'`）がある行は読めません**（`TimeSpan` は年と月を持てず、Npgsql が `InvalidCastException` を投げます）。
日と時刻だけの値は、通常どおり読み書きできます。
PostgreSQL は `interval day to second` の列にも月のある値を受け付けるので、`interval` の列はどれも生成時の Info 診断で名指しします。
年と月だけを保存する `interval year`・`interval month`・`interval year to month` の列は、警告で名指しします。
これらの列では 0 でない値の行を読めず、`TimeSpan` の値を書き込むと、日と時刻が落ちてエラーなしに 0 が保存されます。
月数は整数の列で持ってください。
**`inet` の値を `IPAddress` で読むと、ネットマスク（`192.168.0.1/24` の `/24`）は落ちます**（Npgsql の既定の扱い）。
**`inet` の列は EditModel と値オブジェクトには載りません**（EditModel は 1 列＝1 テキスト入力の投影で、`IPAddress` を入力から組み立てる経路を持たないため）。
配列列と同じく、該当する列は生成時の Info 診断で名指しし、その列を含む UNIQUE 制約は EditModel の重複検証から外れます。

SQLite の QuickER 版 Repository では、`cidr`・`inet`・配列の列に値を書き込めません（SQLite のドライバがこれらの型を受けず、例外になります）。
`cidr` の列は、NULL のままの保存と、入っている値の読み取りはできますが、値のある行の重複・参照チェックは例外になります。

PostgreSQL の `date`・`timestamp`・`time with time zone`・`json`・`jsonb`・`xml` の列とその配列の列は、EF Core モードで列の型を宣言するので、EF Core で書けます（[EF Core モード](code-generation-backends.ja.md#ef-core-モードgenerateefcorerepositories)を参照）。

**主キーの列は図の NULL 許容の印に依らず NOT NULL として生成します**（生成する DDL も NOT NULL で作ります）。
プロパティはほかの主キーと同じく NULL を許さない型になり、そう読んだ列は生成時の Info 診断で名指しします。
図と生成コードを合わせるには、図の NULL 許容の印を外してください。

### DB 定義メタ属性

Entity には既定で DataAnnotations と DB 定義メタ属性（`[DbTableMeta]` / `[DbColumnMeta]`）が付き、方言中立の型トークン（`string(50)` / `decimal(10,2)` など）と説明が刻まれます。
生成コードは DB 定義の自己記述ドキュメントとしても機能します。

型トークンでは DB 型の綴りを復元できない列があります（`numeric` は `decimal` へ、`datetime` は `datetime2` へ畳まれます）。
その列については `[DbColumnMeta]` へ元の表記も `NativeType` として記録し、生成時に情報診断で名指しします。
C# リバースが図どおりの型表記を復元できるのは、この記録によるものです。

付与するかどうかは `IncludeDataAnnotations`（既定 ON）で切り替えます。
ただし QuickER 版 Repository・EF Core 版 Repository・インメモリ Repository のいずれかの契約を生成する構成では OFF にできません（診断エラー）。
ランタイムが `[Table]` / `[Key]` をリフレクションで参照するためです。
`[Column]` はこのオプションの対象外で、常に付与されます。
永続化の構造マッピングそのものであり、生成ランタイムはこの属性を持たないプロパティを列として扱わないためです。

## ランタイムパッケージ参照モード（--use-runtime-packages）

既定では、生成コードはランタイム（スキーマ非依存の固定コード）込みのインライン出力で自己完結します。
`--use-runtime-packages` を指定すると固定コードを出力せず、次の NuGet パッケージへの参照で賄います（生成ヘッダと CLI 出力に、必要な PackageReference が案内されます。csproj には手動で追加してください）。

| パッケージ | 内容 | サードパーティ依存 |
|---|---|---|
| `QuickER.Runtime` | 共通基盤・方言中立の契約 | なし |
| `QuickER.Runtime.SqlServer` | QuickER の SQL Server 方言エンジン | Microsoft.Data.SqlClient |
| `QuickER.Runtime.Sqlite` | QuickER の SQLite 方言エンジン | Microsoft.Data.Sqlite・SQLitePCLRaw.bundle_e_sqlite3 |
| `QuickER.Runtime.EntityFrameworkCore` | EF Core 共通部品 | Microsoft.EntityFrameworkCore.Relational |
| `QuickER.Runtime.InMemory` | インメモリエンジン（テスト用） | なし |
| `QuickER.Runtime.AspNetCore` | 生成されるリモートエンドポイントのサーバー側固定エンジン | ASP.NET Core（NuGet 依存ではなく `FrameworkReference`） |
| `QuickER.Runtime.Sync` | 双方向同期エンジン（変更の記録・テーブル記述子・競合の型） | なし |

`QuickER.Runtime` 以外の 6 本は上表に加えて `QuickER.Runtime` への依存を宣言します（nuget.org の Dependencies 欄には、それも並びます）。

パッケージ版とツール版はロックステップ（同一バージョン）で公開されるため、両者には同じバージョンを使ってください。
0.x の間は minor 間の互換性を約束していません（[CONTRIBUTING](../CONTRIBUTING.ja.md) のバージョニング方針を参照）。
DI 登録拡張・`QuickErDbContext`・エンティティ別実装などのスキーマ依存物は、本モードでも常に生成側に出力されます。

### 生成ファイルとパッケージの対応（分割生成時）

ファイル分割生成では固定ランタイムとスキーマ依存コードが別ファイルに分かれ、固定ランタイム側のファイルはパッケージと 1:1 対応します。
命名は「ファイル名・名前空間サフィックス＝パッケージ名のサフィックス」という単一規則です（`Runtime.SqlServer.g.cs` → 名前空間 `{Runtime}.SqlServer` → パッケージ `QuickER.Runtime.SqlServer`）。
以下の `{Runtime}` はランタイム名前空間（既定 `{RootNamespace}.Runtime`）を指します。

| 生成ファイル（名前空間） | 対応パッケージ | 内容 |
|---|---|---|
| `Runtime.g.cs`（`{Runtime}`） | `QuickER.Runtime` | 共有基盤（基底クラス・属性・VO 基底・JSON コンバータ）＋方言中立の契約（`IRepository`・クエリ基盤・リモートクライアント固定部） |
| `Runtime.SqlServer.g.cs` / `Runtime.Sqlite.g.cs`（`{Runtime}.{方言}`） | `QuickER.Runtime.SqlServer` / `QuickER.Runtime.Sqlite` | 方言エンジン（方言 Repository 基底・式木翻訳・実行器・接続ファクトリ） |
| `Runtime.EntityFrameworkCore.g.cs`（`{Runtime}.EntityFrameworkCore`） | `QuickER.Runtime.EntityFrameworkCore` | EF Core 共通部品（`TContext : DbContext` ジェネリックの Repository 基底・VO 翻訳プラグイン） |
| `Runtime.InMemory.g.cs`（`{Runtime}.InMemory`） | `QuickER.Runtime.InMemory` | インメモリ基盤（ストア・Repository 基底・保存ステージング） |
| `Runtime.AspNetCore.g.cs`（`{Runtime}.AspNetCore`） | `QuickER.Runtime.AspNetCore` | サーバー側固定エンジン（`RemoteServerEngine`＝リクエスト読み取り・エラー分類・詳細公開ポリシー・バイナリ転送の補助・ CRUD／グラフ保存／重複事前チェック／バイナリ列の汎用エンドポイントマッピング） |
| `Runtime.Sync.g.cs`（`{Runtime}.Sync`） | `QuickER.Runtime.Sync` | 同期エンジン（`SyncEngine`・`SyncTable<,>`・`SyncTableDescriptor<,>`・変更の記録の `SyncLocalTracking` と `SyncLocalTrackingGuard`・オプション／結果／競合の型。リモートサービス併用時は同期エンベロープと HTTP ソース） |
| `Repositories.g.cs`・`Repositories.SqlServer.g.cs` / `Repositories.Sqlite.g.cs` / `Repositories.EntityFrameworkCore.g.cs` / `Repositories.InMemory.g.cs` / `Repositories.Sync.g.cs` / `Repositories.Http.g.cs`・`RemoteServer.g.cs` | —（対応パッケージなし＝常に生成） | スキーマ依存物のみ（per-entity の契約と実装・DI 登録・`QuickErDbContext` と Fluent 構成・射影 DTO・per-entity のエンドポイント（`GeneratedRemoteEndpoints`）・per-table の同期記述子・差分ソース・同期の DI 登録）。リモートサービス併用時、HTTP クライアント（`Http{Entity}RemoteRepository` と DI 登録）は専用の `Repositories.Http.g.cs` へ分かれ、契約ファイルはインターフェイスだけに保たれます（名前空間は契約と同一のため型名は変わりません） |

`Runtime.g.cs` は常に出力され、それ以降のファイルは有効にした機能の分だけ出力されます。
方言ファイルは QuickER 版 Repository を生成するとき、EF Core ファイルは `GenerateEfCoreRepositories`、インメモリファイルは `GenerateInMemoryRepositories`、ASP.NET Core ファイルは `GenerateRemoteServices`、同期ファイルは `GenerateSyncSupport` のときだけです。
参照すべきパッケージの集合と、そのまま一致します。

この構成のため、`--use-runtime-packages` の意味は 1 つに収まります。
**`Runtime*.g.cs` を 1 本も出力せず、生成コードの `using` が `{Runtime}…` ではなく固定のパッケージ名前空間（`QuickER.Runtime`・`QuickER.Runtime.SqlServer` …）を指すようになる**、それだけです。
`Repositories*` 側はモードの ON / OFF で内容が変わりません。

なお、ファイル名・名前空間の `EntityFrameworkCore` はパッケージ名へ揃えるためのもので、C# の型名はこれに揃えません（`EfCore{Entity}Repository`・`QuickErDbContext`・`AddGeneratedEfCoreRepositories`）。

`Entities.g.cs`・`ValueObjects.g.cs`・`EditModels.g.cs`・`Mappers.g.cs` は全体がスキーマ依存で、本モードでも内容は変わりません。
`RemoteServer.g.cs` もスキーマ依存ですが、分割時はその裏側の固定エンジンが `Runtime.AspNetCore.g.cs`（パッケージ参照モードでは `QuickER.Runtime.AspNetCore`）へ分かれ、ファイル本体には per-entity のエンドポイントと `OnServerError` フックだけが残ります。
非分割（インライン）生成では、エンジンが `RemoteServer.g.cs` 自身に同居します。
いずれの場合も ASP.NET Core の `FrameworkReference` を要するため別ファイルのままで、上記のそれ以外は非分割時に 1 ファイルへ連結されます。

## 層別フォルダ出力（--layered-output）

`--layered-output`（設定キー `LayeredOutput`・既定 OFF）は、分割生成された各ファイルを出力ディレクトリ配下の層別サブフォルダへ振り分け、各層を独立プロジェクトにできるようにします。
DDD 風のドメイン／プレゼンテーション／インフラストラクチャ分割と、リモートサービス生成時のサーバープロジェクトです。
`SplitFilesByCategory` を自動的に含意します（単一ファイルはフォルダへ割れないためです）。

バケットと層の対応は固定です。

| 層（既定フォルダ） | ファイル |
|---|---|
| ドメイン（`Domain/`） | `Entities.g.cs`・`ValueObjects.g.cs`・`Repositories.g.cs`（契約）・`Runtime.g.cs`（インラインランタイム） |
| プレゼンテーション（`Presentation/`） | `EditModels.g.cs`・`Mappers.g.cs` |
| インフラストラクチャ（`Infrastructure/`） | `Repositories.SqlServer.g.cs` / `.Sqlite` / `.EntityFrameworkCore` / `.InMemory` / `.Sync` / `.Http` と対応する固定 infra の `Runtime.{...}.g.cs` |
| サーバー（`Server/`） | `RemoteServer.g.cs`・`Runtime.AspNetCore.g.cs`（ASP.NET Core の `FrameworkReference` を要するため、通常のクラスライブラリには置けません） |
| 出力ディレクトリ直下 | API リファレンス（`*.g.md`）。どの csproj にも属さないためです。`--api-docs-subdir` で `docs` などのサブフォルダへ移せます（層とは独立） |

各層のフォルダは `--domain-layer-dir` / `--presentation-layer-dir` / `--infrastructure-layer-dir` / `--server-layer-dir`（設定キー `DomainLayerDirectory`・`PresentationLayerDirectory`・`InfrastructureLayerDirectory`・`ServerLayerDirectory`）で上書きできます。
値は出力ディレクトリからの相対パスで、複数階層（`MyApp.Domain/Generated`）も指定できます。
そのため、出力ディレクトリをソリューションのソースフォルダへ向ければ、各プロジェクトの中へ直接生成できます。
絶対パス・ドライブ指定・`.` と `..`・空の区間・ファイル名に使えない文字・区間の先頭の空白・区間の末尾の `.` と空白・`~`・予約されたデバイス名（`CON` など）・255 文字を超える区間は生成時エラーとして拒否され（エラーに当たった規則が出ます）、空の値は既定フォルダ名へフォールバックします。

**名前空間の既定は層フォルダに追従し**、フォルダと名前空間が揃います。
各層の名前空間ルートはフォルダパスの区切りを `.` に変換したもので（フォルダ `MyApp.Domain/Generated` ならルートは `MyApp.Domain.Generated`）、「プロジェクトフォルダ名＝RootNamespace」という csproj の慣行と一致します。
各種別はそのルートの下へ `{ルート}.{接尾辞}` でぶら下がります。

| 層（フォルダ `MyApp.Domain` 等） | 名前空間 |
|---|---|
| ドメイン | `MyApp.Domain.Entities` / `.ValueObjects` / `.Repositories`（契約） / `.Runtime` |
| プレゼンテーション | `MyApp.Presentation.EditModels` / `.Mappers` |
| インフラストラクチャ | `MyApp.Infrastructure.SqlServer` / `.Sqlite` / `.EntityFrameworkCore` / `.InMemory` / `.Sync` / `.Http`。各系統の固定 infra ファイル（`Runtime.SqlServer.g.cs` 等）と per-entity ファイル（`Repositories.SqlServer.g.cs` 等）は、同一の名前空間を共有します |
| サーバー | `MyApp.Server.RemoteServer` / `.AspNetCore` |

明示の名前空間オプション（`EntityNamespace`・`RepositoryNamespace` 等）は、導出より優先されます。
名前空間として成立しないフォルダ名（ハイフン等）は生成時エラーになります（その層の名前空間をすべて明示指定している場合を除きます）。
通常の分割出力では、方言実装は別プロジェクトに置いても契約名前空間の下（`{契約}.SqlServer`）にぶら下がり、ドメインの名前空間になります。
層別出力ではインフラ層ルートの下になります。
層別出力では既定の名前空間に `RootNamespace` が入りません（層フォルダが代わりを務めます）。

層別出力について、押さえておくべき点です。

- **変わるのは名前空間・ファイル配置・固定ランタイムの可視性だけです。**
  `namespace` 宣言・`using` 行・完全名で書いた型の名前空間を除けば、スキーマ依存の生成コードは通常の分割出力と一致し、API リファレンス（`.g.md`）には実際の（導出後の）名前空間が載ります。
  固定ランタイム（`Runtime*.g.cs`）は public で出力されます。
  各層は別アセンブリであり、同じ理由で同じ型を public として配布している NuGet パッケージと同一の規則です。
  そのため生成プロジェクトは素のプロジェクト参照だけでビルドでき、`InternalsVisibleTo` の手書きは不要です。
- リポジトリ契約は DDD のポートとしてドメイン層に置かれます。
  プレゼンテーションプロジェクト（EditModel の DB 照合は `I{Entity}Repository` 経由）はドメインプロジェクトへの参照だけで成立し、インフラストラクチャは「ドメインの契約を実装する側」になります。
  プロジェクト参照は `プレゼンテーション → ドメイン ← インフラストラクチャ ← サーバー` です（サーバープロジェクトは DI 組み立てのため、インフラストラクチャも参照します）。
- インラインランタイム（`Runtime.g.cs`）はドメイン層に入ります。
  これはパッケージ参照モードと対称です。
  `--use-runtime-packages` ならドメインプロジェクトが代わりに `QuickER.Runtime` を参照し、いずれの場合も他の層にはドメイン参照経由で推移的に届きます。
- モードの切替（や層フォルダ名・サブフォルダ名の変更）をしても、以前の場所に書かれたファイルは削除されません。
  手動で削除してください。

各層のプロジェクト参照の向きは次のとおりです。

```mermaid
flowchart LR
  pres["プレゼンテーション（EditModel・Mapper）"] --> dom["ドメイン（エンティティ・値オブジェクト・リポジトリ契約・インラインランタイム）"]
  infra["インフラストラクチャ（リポジトリ実装と固定 infra）"] --> dom
  srv["サーバー（RemoteServer.g.cs・Runtime.AspNetCore.g.cs）"] --> infra
  srv --> dom
```

## 生成コードのサブフォルダ（--code-subdir）

`--code-subdir`（設定キー `CodeSubdirectory`・既定は指定なし）は、生成コード（`.g.cs`）をもう 1 段下のサブフォルダへ出します。
層別出力では層フォルダの下、そうでなければ出力ディレクトリの下です。
全出力モード（非分割・分割・層別）で有効で、生成コードと手書きコードを同じプロジェクトの中で分けるために使います。

**名前空間には一切影響しません。**
層フォルダと違い、この値は名前空間の導出に入りません。
だから、手書きの partial クラスを「生成物と同じ名前空間・親フォルダ」に置けます。

```
MyApp.Domain/                        ← --domain-layer-dir
  Generated/                         ← --code-subdir
    Entities.g.cs                    namespace MyApp.Domain.Entities
    Repositories.g.cs                namespace MyApp.Domain.Repositories
  OrderEntity.Rules.cs               namespace MyApp.Domain.Entities（手書きの partial）
  Services/                          ← 手書き
MyApp.Infrastructure/
  Generated/
    Repositories.SqlServer.g.cs      namespace MyApp.Infrastructure.SqlServer
    Runtime.SqlServer.g.cs
EcOrder.g.md                         ← サブフォルダに追随しない（下記）
```

SDK 形式のプロジェクトは `**/*.cs` を暗黙に取り込むため、サブフォルダを掘っても csproj に手を入れる必要はありません。
フォルダ単位で「まとめて消して再生成する」「アナライザの対象から外す」といった扱いができるようになります。

値は複数階層（`Generated/QuickER`）も指定できます。
層フォルダと同じ形（絶対パス・ドライブ指定・`.` と `..`・空の区間・ファイル名に使えない文字・区間の先頭の空白・区間の末尾の `.` と空白・`~`・予約されたデバイス名（`CON` など）・255 文字を超える区間）は生成時エラーですが、**名前空間に現れないため C# 識別子である必要はありません**（`generated-code` のような名前も使えます）。
API リファレンス（`.g.md`）はこのサブフォルダに追随しません。
ドキュメントの置き場を決めるのは `--api-docs-subdir` だけです。

GUI では生成ダイアログの「出力先」欄で、出力先パスのすぐ下に「サブフォルダ」として並びます（出力モード・層別出力のチェックとは独立に、常に指定できます）。

## API リファレンス（.g.md）

生成コードと同名ベースの API リファレンス Markdown を追加出力できます。
GUI の生成ダイアログの「API リファレンス (.g.md) を出力する」チェック、または CLI の `--generate-api-docs` フラグで有効化します（既定 OFF）。
DB アクセスの選択（なし / QuickER 版 Repository / EF Core 版 Repository）とは独立して、常に選択できます。

有効化すると、`.g.cs` と同じベース名の Markdown が出力されます。
英語版は `.g.md`、日本語版は `.ja.g.md` です（例: `EcOrder.g.cs` → `EcOrder.g.md` / `EcOrder.ja.g.md`）。
カテゴリ別分割モードでは、`Entities.g.cs` 等の固定名と同じ流儀の固定名 `ApiDocs.g.md` / `ApiDocs.ja.g.md` になります。
内容は次のとおりです。

- エンティティ一覧と、各エンティティのプロパティ表（DB 型トークン込み。`string(50)` / `decimal(10,2)` など）
- Repository 契約（`IRepository<TEntity, TKey>` と各エンティティのインターフェイス）。
  Repository 契約を生成する構成でのみ含まれます
- DI 登録・CRUD・クエリの使い方例。
  同じく Repository 契約を生成する構成でのみ含まれます（DB アクセス「なし」では、これらの節は省略されます）
- 生成ファイル構成表

出力する言語は GUI の「言語」（英語 / 日本語 / 両方）、または CLI の `--api-docs-lang` フラグで選びます（設定キー `ApiDocsLanguage`、値は `English` / `Japanese` / `Both`、既定 `English`、`--generate-api-docs` が前提）。

| `ApiDocsLanguage` | 出力されるファイル |
|---|---|
| `English` | `EcOrder.g.md` |
| `Japanese` | `EcOrder.ja.g.md` |
| `Both` | `EcOrder.g.md` と `EcOrder.ja.g.md` |

日本語版だけを出力するときもファイル名は `.ja.g.md` のままなので、言語を切り替えてもファイル名は変わりません。
英語版と日本語版は構成・内容が同じで、見出しと説明文だけが違います。
設定ファイルでは値を名前で書き、大文字小文字は区別しません（`"ApiDocsLanguage": "Japanese"`）。

Markdown は既定で出力ディレクトリ直下に出ます。
`--api-docs-subdir`（設定キー `ApiDocsSubdirectory`）で、出力ディレクトリからの相対パスのサブフォルダへ移せます（例: `docs`・複数階層可・絶対パスと `..` は拒否）。
全出力モードで有効で、層別出力ではドキュメントを層プロジェクトの外へ寄せる用途に使えます。

ファイル名は `--api-docs-file`（設定キー `ApiDocsFileName`）で変えられます（例: `--api-docs-file Api.md` → `Api.g.md`／日本語版は `Api.ja.g.md`）。
拡張子は `.g.md` へ正規化されるため、`Api` / `Api.md` / `Api.g.md` のどれを渡しても結果は同じです（生成物の上書きは `.g.md` / `.g.cs` だけに限っているため、拡張子は指定に委ねません）。
指定は出力モードに依らず優先され、未指定なら導出名（非分割は出力ファイル名のベース名、分割は `ApiDocs.g.md`）になります。
指定できるのはファイル名だけで、パス区切りを含む指定は生成時エラーです（置き場を決めるのは `--api-docs-subdir` の役割です）。
GUI では「出力先サブフォルダ」の下の「出力ファイル名」欄で指定し、空欄のときは実際に使われる名前がグレーで表示されます（出力ファイル名・出力モード・言語の変更に追従します）。

`.g.md` / `.ja.g.md` は自動生成ファイルです。
再生成で上書きされるため、直接編集しないでください。

## 生成ファイルのヘッダー

生成される `.g.cs` ファイルはどれも次の 3 行で始まります。

```csharp
// <auto-generated />
// Generated by QuickER 0.2.0
// Content hash: sha256:3f7a…
```

1 行目はコンパイラ・アナライザー・整形ツール（CSharpier など）にこのファイルを対象外とするよう伝えます。
2 行目はファイルを生成した QuickER の版です（API リファレンスにも同じ行を HTML コメントとして載せます）。
3 行目は生成後に手で編集されたかを QuickER が判定するための内容ハッシュです。

### 編集されたファイルの上へ再生成するとき

QuickER は書き込む前に置き換え対象の `.g.cs` をすべて照合します。
手で編集されたファイルが 1 つでもあれば、判断を仰ぐまで何も書きません。

| 入口 | 編集されたファイルがあるとき | 上書きするには |
|---|---|---|
| GUI | 編集されたファイルの一覧つきで確認する。キャンセルなら何も書かない | OK を選ぶ |
| CLI（`generate` / `scaffold`） | 一覧を標準エラーへ出し、何も書かずに終了コード `2` で終わる | `--force` を付ける |
| MCP（`generate_csharp`） | 失敗として一覧を返す | `force: true` を渡す |

変更を残したい場合は、`.g.cs` 自体ではなく別のファイルに書いてください（生成されたクラスと対になる `partial` クラス）。

### 何を編集とみなすか

ハッシュは本文から次の 3 つを除いて計算します。

1. 版の行とハッシュの行
2. 空白・改行コード・BOM
3. `}` / `)` / `]` の直前のカンマ

そのため、整形（CSharpier、IDE の「ドキュメントのフォーマット」、git の改行コード変換）や QuickER の版上げは編集とみなしません。
裏返しに、空白だけを変える編集（文字列リテラル内の空白を含む）も検出しません。

ハッシュの行がないファイルは照合せずに上書きします（以前の QuickER で生成したもの、ヘッダーを消したもの）。
API リファレンス（`.g.md`）も照合しません。
ハッシュは誰でも計算し直せるので、うっかりした編集を見つけるためのものであり、改ざんの防止にはなりません。

## 既存コードベースとの共存

稼働中のシステムには手書きやスキャフォールドで作ったエンティティ・データアクセス資産がすでにあるはずです。
DB 取込で図を手に入れたあと、それらと生成コードをどう付き合わせるかには段階があり、**どの段階で止めても成立します**。

- **生成を使わない共存**：図をレビュー・定義書出力・差分同期のためだけに使い、コードには一切触れない使い方です。
  既存のデータ層はそのまま残ります。
  スキーマの単一情報源としての価値（再エクスポートで定義書を図へ追従させられること・DB との差分検出）は、この段階だけでも得られます
- **基本生成だけの共存**：DB アクセス「なし」で Entity / EditModel / Mapper だけを生成し、画面まわりに使う段階です。
  データアクセスは既存資産のままで、生成コードは読み書きに関与しません
- **新規機能からの段階導入**：新しく作る機能だけ QuickER 版 Repository（または EF Core 版 Repository）を使い、既存コードは触るときに移行する段階です。
  生成コードは同じスキーマへの素の ADO / EF Core アクセスなので、既存のデータ層と同じデータベースを共有できます（両者にまたがるトランザクション境界と接続管理の設計は、利用側の責任です）。
  既存システムが EF Core code-first の場合も、既存 DbContext と同居できます。
  生成される `QuickErDbContext` は既存スキーマへの接続専用（マイグレーション非関与）だからです（1 つの DB に複数コンテキストを持つ、一般的なパターンです）

共存時の実務的な注意は 2 点です。

- **名前空間で分離する**：`RootNamespace`（と必要なら出力先プロジェクト）を既存コードと分けておけば、同名クラスがあっても共存できます（両方を使う箇所では、名前空間修飾か using エイリアスで区別します）
- **既存資産を図へ起こす入口は DB 取込**：GUI の「コード取込」（C# リバース）が対象にするのは、QuickER が `IncludeDataAnnotations` ON で生成した `.g.cs` のみで、手書き POCO は対象外です。
  既存資産の構造はコードではなく稼働 DB から取り込んでください（[データベース連携](database.ja.md)を参照）

## ライセンス注記

コード生成エンジン（`QuickER.CodeGen.CSharp` / `CodeGen.UI` / `Cli`）には、[PolyForm Noncommercial 1.0.0](../LICENSE-NC.md) と追加許諾が適用されます。
この追加許諾により、**現行リリースは商用利用を含め全員無料**です。
提供方針（将来の有償化の可能性を含む）は、[ライセンスガイド](../LICENSING.ja.md)を参照してください。

**生成されたコードとランタイムパッケージ（MIT）は、あなたの成果物側です。**
[LICENSE-NC.md](../LICENSE-NC.md) は生成物の利用・改変・配布・販売について、目的を問わず恒久的で取消不能な許諾を全員に与えており、クレジット表記も不要です。
